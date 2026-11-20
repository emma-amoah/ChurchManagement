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
    Task<UserDto> RegisterAsync(RegisterRequest request, CancellationToken ct);
    Task<AuthResponse> LoginAsync(LoginRequest request, string? ip, CancellationToken ct);
    Task<AuthResponse> RefreshAsync(string refreshToken, string? ip, CancellationToken ct);
    Task LogoutAsync(Guid userId, string refreshToken, CancellationToken ct);
    Task ChangePasswordAsync(Guid userId, ChangePasswordRequest request, CancellationToken ct);
    Task ForgotPasswordAsync(string email, CancellationToken ct);
    Task ResetPasswordAsync(ResetPasswordRequest request, CancellationToken ct);
}

public class AuthService(
    AppDbContext db,
    UserManager<ApplicationUser> userManager,
    ITokenService tokens,
    IServiceScopeFactory scopeFactory,
    IOptions<JwtOptions> jwtOptions,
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

    public async Task<UserDto> RegisterAsync(RegisterRequest request, CancellationToken ct)
    {
        var address = request.Email.Trim();
        if (await userManager.FindByEmailAsync(address) is not null)
            throw new ConflictException("An account with this email already exists.");

        // Self-registration joins the church the request is for (its code, or the default church)
        if (!tenant.HasTenant)
            throw new BadRequestException("Church not found. Check the church code.");

        var user = new ApplicationUser
        {
            Id = Guid.CreateVersion7(),
            UserName = address,
            Email = address,
            FullName = request.FullName.Trim(),
            IsActive = true,
            CreatedAt = Now,
            TenantId = tenant.TenantId
        };

        // User + role are two writes: both or neither.
        await using var tx = await db.Database.BeginTransactionAsync(ct);
        Ensure(await userManager.CreateAsync(user, request.Password));
        Ensure(await userManager.AddToRoleAsync(user, Roles.Member));
        await tx.CommitAsync(ct);

        logger.LogInformation("User {UserId} registered", user.Id);
        return UserService.ToDto(user, [Roles.Member]);
    }

    public async Task<AuthResponse> LoginAsync(LoginRequest request, string? ip, CancellationToken ct)
    {
        var attempted = request.Email.Trim();
        var user = await userManager.FindByEmailAsync(attempted);
        if (user is null)
        {
            Audit(ActivityLevel.Warning, "Sign-in failed: no account with this email", null, attempted, tenant.HasTenant ? tenant.TenantId : null);
            throw new UnauthorizedException(InvalidCredentials);
        }

        if (await userManager.IsLockedOutAsync(user))
        {
            Audit(ActivityLevel.Warning, "Sign-in refused: account is locked", user);
            throw new UnauthorizedException("This account is temporarily locked. Try again later.");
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
        var access = tokens.CreateAccessToken(user, roles);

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
            User = UserService.ToDto(user, roles)
        };
    }

    private Task<int> RevokeAllAsync(Guid userId, CancellationToken ct)
    {
        var now = Now;
        return db.RefreshTokens
            .Where(t => t.UserId == userId && t.RevokedAt == null)
            .ExecuteUpdateAsync(s => s.SetProperty(t => t.RevokedAt, now), ct);
    }

    private static void Ensure(IdentityResult result)
    {
        if (!result.Succeeded)
            throw new BadRequestException(string.Join(" ", result.Errors.Select(e => e.Description)));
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
