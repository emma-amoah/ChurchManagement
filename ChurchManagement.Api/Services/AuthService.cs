using ChurchManagement.Api.Helpers;
using ChurchManagement.Api.Data;
using ChurchManagement.Api.Models;
using ChurchManagement.Api.Models.Entities;
using ChurchManagement.Api.Dtos;
using ChurchManagement.Api.Services.Activity;
using ChurchManagement.Api.Services.Email;
using ChurchManagement.Api.Services.Tenancy;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace ChurchManagement.Api.Services;

public interface IAuthService
{
    Task<AuthResponse> LoginAsync(LoginRequest request, string? ip, CancellationToken ct);
    Task<AuthResponse> RefreshAsync(string refreshToken, string? ip, CancellationToken ct);
    Task LogoutAsync(Guid userId, string refreshToken, CancellationToken ct);
    Task ChangePasswordAsync(Guid userId, ChangePasswordRequest request, CancellationToken ct);
    Task ForgotPasswordAsync(string email, CancellationToken ct);
    Task ResetPasswordAsync(ResetPasswordRequest request, CancellationToken ct);
    Task LockAsync(string refreshToken, CancellationToken ct);
    Task<AuthResponse> UnlockAsync(string refreshToken, string pin, string? ip, CancellationToken ct);
    Task SetPinAsync(Guid userId, SetPinRequest request, CancellationToken ct);
    Task RemovePinAsync(Guid userId, CancellationToken ct);
}

public class AuthService(
    AppDbContext db,
    UserManager<ApplicationUser> userManager,
    ITokenService tokens,
    IServiceScopeFactory scopeFactory,
    IOptions<JwtOptions> jwtOptions,
    IOptions<PinOptions> pinOptions,
    IOptions<EmailOptions> emailOptions,
    TimeProvider time,
    ITenantContext tenant,
    ITenantDirectory directory,
    IActivityLog activity,
    IHttpContextAccessor http,
    ILogger<AuthService> logger) : IAuthService
{
    private const string InvalidCredentials = "Invalid email or password.";
    private const string InvalidRefresh = "Invalid or expired refresh token.";

    private DateTime Now => time.GetUtcNow().UtcDateTime;

    public async Task<AuthResponse> LoginAsync(LoginRequest request, string? ip, CancellationToken ct)
    {
        var attempted = request.Email.Trim();
        var user = await userManager.FindByEmailAsync(attempted);
        if (user is null)
        {
            // Do the same amount of work as for a real account, so the response time does not reveal which emails exist
            userManager.PasswordHasher.HashPassword(new ApplicationUser(), request.Password);

            // The typed text is deliberately NOT stored: people sometimes type their password into the email box,
            // and a password such as "P@ssw0rd!" passes as an email address.
            Audit(ActivityLevel.Warning, "Sign-in failed: no account with this email", null, "(unknown email)", tenant.HasTenant ? tenant.TenantId : null);
            throw new UnauthorizedException(InvalidCredentials);
        }

        if (await userManager.IsLockedOutAsync(user))
        {
            // Same message as a wrong password. A different one would confirm that the email has an account:
            // anyone could fail five times on an email and see whether the answer changes.
            Audit(ActivityLevel.Warning, "Sign-in refused: account is locked", user);
            throw new UnauthorizedException(InvalidCredentials);
        }

        if (!await userManager.CheckPasswordAsync(user, request.Password))
        {
            await userManager.AccessFailedAsync(user); // counts toward lockout
            var lockedNow = await userManager.IsLockedOutAsync(user);
            Audit(ActivityLevel.Warning, lockedNow ? "Sign-in failed: wrong password, account is now locked" : "Sign-in failed: wrong password", user);
            throw new UnauthorizedException(InvalidCredentials);
        }

        // Checked after the password so a wrong password and an inactive account look the same to outsiders.
        if (!user.IsActive)
        {
            Audit(ActivityLevel.Warning, "Sign-in refused: account is deactivated", user);
            throw new UnauthorizedException(InvalidCredentials);
        }

        // A church that signed itself up cannot be used until the administrator's email is confirmed. Said plainly,
        // because the password was right, so this reveals nothing to a stranger.
        if (user.TenantId is { } signedUpChurch &&
            await db.Tenants.AsNoTracking().AnyAsync(t => t.Id == signedUpChurch && t.Status == TenantStatus.Unverified, ct))
        {
            Audit(ActivityLevel.Info, "Sign-in refused: email not confirmed yet", user);
            throw new UnauthorizedException("Please confirm your email first. We sent a link when you signed up; you can ask for a new one below.");
        }

        // With a church code the account must belong to that church. Same message as a wrong password,
        // so nobody can use the sign-in page to find out which church an email belongs to.
        // The platform account (no church) is not tied to a code.
        if (!string.IsNullOrWhiteSpace(request.ChurchCode) && user.TenantId is { } accountChurch)
        {
            var church = await directory.FindByCodeAsync(request.ChurchCode, ct);
            if (church is null || church.Id != accountChurch)
            {
                Audit(ActivityLevel.Warning, "Sign-in refused: church code does not match the account", user);
                throw new UnauthorizedException(InvalidCredentials);
            }
        }

        // People whose role handles money, people or messages must also give their church code
        // (the same people who must have a PIN). Everyone else may leave it out.
        if (string.IsNullOrWhiteSpace(request.ChurchCode) && user.TenantId is not null)
        {
            var held = await userManager.GetRolesAsync(user);
            var (_, abilities) = await ChurchRoleService.ForUserAsync(db, user, held, ct);
            if (PinRules.MustSetPin(held, abilities))
            {
                Audit(ActivityLevel.Info, "Sign-in refused: church code needed for this role", user);
                throw new UnauthorizedException("Enter your church code to sign in. Ask your church administrator if you do not know it.");
            }
        }

        await userManager.ResetAccessFailedCountAsync(user);

        var response = await IssueTokensAsync(user, ip, replacing: null, ct);
        logger.LogInformation("User {UserId} logged in", user.Id);
        Audit(ActivityLevel.Info, "Signed in", user);
        return response;
    }

    public async Task<AuthResponse> RefreshAsync(string refreshToken, string? ip, CancellationToken ct)
    {
        var hash = tokens.Hash(refreshToken);
        var stored = await db.RefreshTokens.SingleOrDefaultAsync(t => t.TokenHash == hash, ct)
                     ?? throw new UnauthorizedException(InvalidRefresh);

        if (stored.RevokedAt is not null)
        {
            // A revoked token was used again: assume it was stolen and kill every session of that user.
            logger.LogWarning("Refresh token reuse detected for user {UserId}; revoking all sessions", stored.UserId);
            await RevokeAllAsync(stored.UserId, ct);
            throw new UnauthorizedException(InvalidRefresh);
        }

        if (stored.ExpiresAt <= Now)
            throw new UnauthorizedException(InvalidRefresh);

        var user = await userManager.FindByIdAsync(stored.UserId.ToString());
        if (user is null || !user.IsActive)
            throw new UnauthorizedException(InvalidRefresh);

        // Away for a while (or the device locked itself): the session stays alive but needs the PIN.
        // The token is left untouched so the same session continues after /auth/unlock.
        if (PinRules.IsPinRequired(user.PinHash is not null, stored.RequiresPin, stored.CreatedAt, Now,
                pinOptions.Value.IdleMinutes, jwtOptions.Value.AccessTokenMinutes))
            throw new PinRequiredException();

        // Rotation: the old token is revoked and replaced in the same SaveChanges as the new one is added.
        return await IssueTokensAsync(user, ip, replacing: stored, ct);
    }

    public async Task LogoutAsync(Guid userId, string refreshToken, CancellationToken ct)
    {
        var hash = tokens.Hash(refreshToken);
        var stored = await db.RefreshTokens
            .SingleOrDefaultAsync(t => t.TokenHash == hash && t.UserId == userId, ct);

        // Idempotent: unknown or already-revoked tokens are simply ignored.
        if (stored is { RevokedAt: null })
        {
            stored.RevokedAt = Now;
            await db.SaveChangesAsync(ct);
        }
    }

    public async Task ChangePasswordAsync(Guid userId, ChangePasswordRequest request, CancellationToken ct)
    {
        var user = await userManager.FindByIdAsync(userId.ToString())
                   ?? throw new NotFoundException("User not found.");

        var result = await userManager.ChangePasswordAsync(user, request.CurrentPassword, request.NewPassword);
        if (!result.Succeeded)
            throw new BadRequestException(string.Join(" ", result.Errors.Select(e => e.Description)));

        await RevokeAllAsync(userId, ct); // force every device to log in again
        logger.LogInformation("User {UserId} changed their password", userId);
        Audit(ActivityLevel.Info, "Changed their password", user);
    }

    public async Task ForgotPasswordAsync(string address, CancellationToken ct)
    {
        // Always behaves the same from the outside, so it cannot be used to discover which emails exist.
        var user = await userManager.FindByEmailAsync(address.Trim());
        if (user is null || !user.IsActive) return;

        var token = await userManager.GeneratePasswordResetTokenAsync(user);
        var link = $"{emailOptions.Value.FrontendBaseUrl.TrimEnd('/')}/reset-password" +
                   $"?email={Uri.EscapeDataString(user.Email!)}&token={Uri.EscapeDataString(token)}";

        SendInBackground(user.Email!, "Reset your password",
            $"Hello {user.FullName},{Environment.NewLine}{Environment.NewLine}" +
            $"Use this link to reset your password. It expires in one hour:{Environment.NewLine}{link}{Environment.NewLine}{Environment.NewLine}" +
            "If you did not ask for this, ignore this message.");
    }

    public async Task ResetPasswordAsync(ResetPasswordRequest request, CancellationToken ct)
    {
        const string invalid = "Invalid or expired reset token.";

        var user = await userManager.FindByEmailAsync(request.Email.Trim())
                   ?? throw new BadRequestException(invalid);

        var result = await userManager.ResetPasswordAsync(user, request.Token, request.NewPassword);
        if (!result.Succeeded)
        {
            if (result.Errors.Any(e => e.Code == nameof(IdentityErrorDescriber.InvalidToken)))
                throw new BadRequestException(invalid);
            throw new BadRequestException(string.Join(" ", result.Errors.Select(e => e.Description)));
        }

        await userManager.SetLockoutEndDateAsync(user, null);
        await userManager.ResetAccessFailedCountAsync(user);
        await RevokeAllAsync(user.Id, ct);
        SendInBackground(user.Email!, "Your password was changed",
            $"Hello {user.FullName},{Environment.NewLine}{Environment.NewLine}" +
            $"Your password was changed on {time.GetUtcNow():dd MMM yyyy 'at' HH:mm} UTC and every device was signed out.{Environment.NewLine}{Environment.NewLine}" +
            "If this was not you, contact your church administrator straight away.");
        logger.LogInformation("User {UserId} reset their password", user.Id);
        Audit(ActivityLevel.Info, "Reset their password with an emailed link", user);
    }

    // The browser calls this after its own idle timer fires, so a refresh on the next visit asks for the PIN
    public async Task LockAsync(string refreshToken, CancellationToken ct)
    {
        var hash = tokens.Hash(refreshToken);
        var stored = await db.RefreshTokens.SingleOrDefaultAsync(t => t.TokenHash == hash, ct);
        if (stored is null || !stored.IsActive(Now) || stored.RequiresPin) return; // nothing to lock; stay silent

        var user = await userManager.FindByIdAsync(stored.UserId.ToString());
        if (user?.PinHash is null) return; // no PIN, so locking would strand the person; the browser signs out instead

        stored.RequiresPin = true;
        await db.SaveChangesAsync(ct);
    }

    public async Task<AuthResponse> UnlockAsync(string refreshToken, string pin, string? ip, CancellationToken ct)
    {
        var hash = tokens.Hash(refreshToken);
        var stored = await db.RefreshTokens.SingleOrDefaultAsync(t => t.TokenHash == hash, ct)
                     ?? throw new UnauthorizedException(InvalidRefresh);

        if (!stored.IsActive(Now))
            throw new UnauthorizedException(InvalidRefresh);

        var user = await userManager.FindByIdAsync(stored.UserId.ToString());
        if (user is null || !user.IsActive || user.PinHash is null)
            throw new UnauthorizedException(InvalidRefresh);

        var check = userManager.PasswordHasher.VerifyHashedPassword(user, user.PinHash, pin);
        if (check == PasswordVerificationResult.Failed)
        {
            stored.PinAttempts++;
            var tooMany = stored.PinAttempts >= pinOptions.Value.MaxAttempts;
            if (tooMany) stored.RevokedAt = Now; // the person must now sign in with their password
            await db.SaveChangesAsync(ct);

            Audit(ActivityLevel.Warning, tooMany ? "Wrong PIN too many times: session ended" : "Wrong PIN entered", user);
            throw new UnauthorizedException(tooMany
                ? "Too many wrong PINs. Please sign in with your password."
                : "That PIN is not correct.");
        }

        var response = await IssueTokensAsync(user, ip, replacing: stored, ct);
        Audit(ActivityLevel.Info, "Unlocked with PIN", user);
        return response;
    }

    public async Task SetPinAsync(Guid userId, SetPinRequest request, CancellationToken ct)
    {
        var user = await userManager.FindByIdAsync(userId.ToString())
                   ?? throw new NotFoundException("User not found.");

        // Changing an existing PIN needs the password, so a borrowed unlocked screen cannot take the account over.
        // The first PIN does not: the person is signed in and must be allowed to set it straight away.
        if (user.PinHash is not null)
        {
            if (string.IsNullOrEmpty(request.Password) || !await userManager.CheckPasswordAsync(user, request.Password))
                throw new BadRequestException("Your password is not correct.");
        }

        if (PinRules.Validate(request.Pin) is { } problem)
            throw new BadRequestException(problem);

        user.PinHash = userManager.PasswordHasher.HashPassword(user, request.Pin);
        Ensure(await userManager.UpdateAsync(user));
        Audit(ActivityLevel.Info, "Set a new PIN", user);
    }

    public async Task RemovePinAsync(Guid userId, CancellationToken ct)
    {
        var user = await userManager.FindByIdAsync(userId.ToString())
                   ?? throw new NotFoundException("User not found.");

        var roles = await userManager.GetRolesAsync(user);
        var (_, permissions) = await ChurchRoleService.ForUserAsync(db, user, roles, ct);
        if (PinRules.MustSetPin(roles, permissions))
            throw new ForbiddenException("Your role must have a PIN, so it cannot be removed.");

        user.PinHash = null;
        Ensure(await userManager.UpdateAsync(user));
        Audit(ActivityLevel.Info, "Removed their PIN", user);
    }

    private static void Ensure(IdentityResult result)
    {
        if (!result.Succeeded)
            throw new BadRequestException(string.Join(" ", result.Errors.Select(e => e.Description)));
    }

    // One line in the church's activity log. Failed attempts matter most when a church says "we can't sign in".
    private void Audit(ActivityLevel level, string summary, ApplicationUser? user, string? attemptedEmail = null, Guid? tenantId = null)
    {
        activity.Write(new ActivityLog
        {
            At = Now,
            TenantId = user?.TenantId ?? tenantId,
            UserId = user?.Id,
            UserName = user?.FullName ?? attemptedEmail,
            Category = ActivityCategory.Auth,
            Level = level,
            Summary = summary,
            TraceId = http.HttpContext?.TraceIdentifier,
            IpAddress = http.HttpContext?.Connection.RemoteIpAddress?.ToString()
        });
    }

    private async Task<AuthResponse> IssueTokensAsync(ApplicationUser user, string? ip, RefreshToken? replacing, CancellationToken ct)
    {
        var roles = await userManager.GetRolesAsync(user);
        var (roleName, permissions) = await ChurchRoleService.ForUserAsync(db, user, roles, ct);
        var access = tokens.CreateAccessToken(user, roles, permissions);

        var raw = tokens.GenerateRefreshToken();
        var entity = new RefreshToken
        {
            UserId = user.Id,
            TokenHash = tokens.Hash(raw),
            CreatedAt = Now,
            ExpiresAt = Now.AddDays(jwtOptions.Value.RefreshTokenDays),
            CreatedByIp = ip
        };
        db.RefreshTokens.Add(entity);

        if (replacing is not null)
        {
            replacing.RevokedAt = Now;
            replacing.ReplacedByTokenHash = entity.TokenHash;
        }

        await db.SaveChangesAsync(ct);

        return new AuthResponse
        {
            AccessToken = access.Token,
            AccessTokenExpiresAtUtc = access.ExpiresAtUtc,
            RefreshToken = raw,
            RefreshTokenExpiresAtUtc = entity.ExpiresAt,
            User = UserService.ToDto(user, roles, user.ChurchRoleId, roleName, permissions)
        };
    }

    private Task<int> RevokeAllAsync(Guid userId, CancellationToken ct)
    {
        var now = Now;
        return db.RefreshTokens
            .Where(t => t.UserId == userId && t.RevokedAt == null)
            .ExecuteUpdateAsync(s => s.SetProperty(t => t.RevokedAt, now), ct);
    }

    private void SendInBackground(string to, string subject, string body)
    {
        _ = Task.Run(async () =>
        {
            try
            {
                using var scope = scopeFactory.CreateScope();
                await scope.ServiceProvider.GetRequiredService<IEmailSender>()
                    .SendAsync(to, subject, body, CancellationToken.None);
            }
            catch (Exception ex)
            {
                logger.LogError(ex, "Email \"{Subject}\" could not be sent", subject);
            }
        });
    }
}
