using ChurchManagement.Api.Data;
using ChurchManagement.Api.Dtos;
using ChurchManagement.Api.Helpers;
using ChurchManagement.Api.Models;
using ChurchManagement.Api.Models.Entities;
using ChurchManagement.Api.Services.Activity;
using ChurchManagement.Api.Services.Email;
using ChurchManagement.Api.Services.Tenancy;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace ChurchManagement.Api.Services.Platform;

// A church signs itself up: it picks its code, becomes its own first administrator, confirms the email,
// and the free trial starts. The back office still creates churches by hand (PlatformService).
public interface ISignupService
{
    Task<CodeAvailabilityDto> CheckCodeAsync(string code, CancellationToken ct);
    Task<IReadOnlyList<PublicPlanDto>> ListPlansAsync(CancellationToken ct);
    Task<SignUpResponse> SignUpAsync(SignUpRequest request, CancellationToken ct);
    Task VerifyEmailAsync(VerifyEmailRequest request, CancellationToken ct);
    Task ResendVerificationAsync(string email, CancellationToken ct);
}

public class SignupService(
    AppDbContext db,
    UserManager<ApplicationUser> userManager,
    ITenantProvisioner provisioner,
    IEntitlementService entitlements,
    ITenantDirectory directory,
    IServiceScopeFactory scopeFactory,
    IOptions<EmailOptions> emailOptions,
    IActivityLog activity,
    IHttpContextAccessor http,
    TimeProvider time,
    ILogger<SignupService> logger) : ISignupService
{
    private DateTime Now => time.GetUtcNow().UtcDateTime;

    public async Task<CodeAvailabilityDto> CheckCodeAsync(string code, CancellationToken ct)
    {
        var clean = code.Trim().ToLowerInvariant();
        var problem = SignupRules.CodeProblem(clean);
        if (problem is null && await db.Tenants.AnyAsync(t => t.Code == clean, ct)) problem = "That code is already taken.";
        return new CodeAvailabilityDto { Code = clean, Available = problem is null, Reason = problem };
    }

    public async Task<IReadOnlyList<PublicPlanDto>> ListPlansAsync(CancellationToken ct)
    {
        var plans = await db.Plans.AsNoTracking().OrderBy(p => p.SortOrder).ThenBy(p => p.MonthlyPrice).ToListAsync(ct);
        return plans.Where(SignupRules.IsForSale).Select(p => new PublicPlanDto
        {
            Code = p.Code, Name = p.Name, Description = p.Description, MonthlyPrice = p.MonthlyPrice, Currency = p.Currency,
            MaxMembers = p.MaxMembers, MaxUsers = p.MaxUsers, AllowMessaging = p.AllowMessaging,
            AllowCustomBranding = p.AllowCustomBranding, AllowCustomSenderId = p.AllowCustomSenderId, MonthlySmsLimit = p.MonthlySmsLimit
        }).ToList();
    }

    public async Task<SignUpResponse> SignUpAsync(SignUpRequest r, CancellationToken ct)
    {
        if (!r.AcceptTerms) throw new BadRequestException("Please accept the Terms of Service and Privacy Policy to continue.");

        if (!r.ConfirmAuthority) throw new BadRequestException("Please confirm that you are authorised to open an account for this church.");
        var phone = SignupIdentity.Phone(r.Phone);
        var role = SignupIdentity.Role(r.Role);
        var (structure, parent) = SignupIdentity.Structure(r.Structure, r.ParentDenomination);

        var email = r.Email.Trim();
        var name = r.ChurchName.Trim();
        var code = SignupRules.Slug(string.IsNullOrWhiteSpace(r.ChurchCode) ? name : r.ChurchCode);
        var check = await CheckCodeAsync(code, ct);
        if (!check.Available) throw new ConflictException(check.Reason ?? "That code cannot be used.");

        // Checked before anything is saved, so a taken email never leaves a church without its administrator
        if (await userManager.FindByEmailAsync(email) is not null)
            throw new ConflictException("An account with this email already exists. Try signing in, or reset your password.");

        var plan = await TrialPlanAsync(ct);
        var tenant = new Tenant
        {
            Name = name,
            Code = code,
            ContactName = r.FullName.Trim(),
            ContactEmail = email,
            ContactPhone = phone,
            ContactRole = role,
            Structure = structure,
            ParentDenomination = parent,
            AuthorityConfirmedAt = Now,
            PlanId = plan.Id,
            BillingCycle = BillingCycle.Monthly,
            Status = TenantStatus.Unverified,
            MemberIdPrefix = ChurchDetailRules.Prefix(r.MemberIdPrefix, name)
        };
        // Checked before anything is saved
        ChurchDetailRules.Apply(tenant, r.DateFounded, r.Region, r.Town, r.Area, required: true, DateOnly.FromDateTime(Now));
        db.Tenants.Add(tenant);
        await db.SaveChangesAsync(ct);
        await provisioner.ProvisionAsync(tenant.Id, ct);

        var user = new ApplicationUser
        {
            Id = Guid.CreateVersion7(),
            UserName = email,
            Email = email,
            EmailConfirmed = false,
            FullName = r.FullName.Trim(),
            IsActive = true,
            CreatedAt = Now,
            TenantId = tenant.Id,
            ChurchRoleId = await db.ChurchRoles.IgnoreQueryFilters()
                .Where(x => x.TenantId == tenant.Id && x.IsSystem && x.Name == Roles.Admin && !x.IsDeleted)
                .Select(x => (Guid?)x.Id).FirstOrDefaultAsync(ct)
        };
        var create = await userManager.CreateAsync(user, r.Password);
        if (!create.Succeeded)
        {
            // Nothing else can reach this church yet, so remove it rather than leave an empty one holding the code
            await RemoveUnusedChurchAsync(tenant.Id, ct);
            throw new BadRequestException(string.Join(" ", create.Errors.Select(e => e.Description)));
        }
        await userManager.AddToRoleAsync(user, Roles.Admin);

        Audit(tenant.Id, user, "Signed up a new church, confirmed authority to act for it and accepted the Terms and Privacy Policy");
        await SendVerificationAsync(user);
        return new SignUpResponse { Email = email, ChurchCode = code, TrialDays = SignupRules.TrialDays };
    }

    public async Task VerifyEmailAsync(VerifyEmailRequest r, CancellationToken ct)
    {
        const string invalid = "This confirmation link is not valid or has expired. Ask for a new one on the sign-in page.";
        var user = await userManager.FindByEmailAsync(r.Email.Trim()) ?? throw new BadRequestException(invalid);

        if (!user.EmailConfirmed)
        {
            var result = await userManager.ConfirmEmailAsync(user, r.Token);
            if (!result.Succeeded) throw new BadRequestException(invalid);
        }

        // The trial starts now (once). An already confirmed account just gets "fine".
        if (user.TenantId is not { } churchId) return;
        var tenant = await db.Tenants.FirstOrDefaultAsync(t => t.Id == churchId, ct);
        if (tenant is null || tenant.Status != TenantStatus.Unverified) return;

        SignupRules.StartTrial(tenant, Now);
        await db.SaveChangesAsync(ct);
        entitlements.Invalidate();
        directory.Forget();
        Audit(tenant.Id, user, $"Confirmed the email: the {SignupRules.TrialDays}-day free trial started");
    }

    public async Task ResendVerificationAsync(string email, CancellationToken ct)
    {
        // Behaves the same whether or not the email exists, so it cannot be used to find out who has an account
        var user = await userManager.FindByEmailAsync(email.Trim());
        if (user is null || user.EmailConfirmed || !user.IsActive) return;
        await SendVerificationAsync(user);
    }

    private async Task SendVerificationAsync(ApplicationUser user)
    {
        var token = await userManager.GenerateEmailConfirmationTokenAsync(user);
        var link = $"{emailOptions.Value.FrontendBaseUrl.TrimEnd('/')}/verify-email" +
                   $"?email={Uri.EscapeDataString(user.Email!)}&token={Uri.EscapeDataString(token)}";
        var to = user.Email!;
        var body = $"Hello {user.FullName},{Environment.NewLine}{Environment.NewLine}" +
                   $"Welcome to Overseer. Confirm your email to start your {SignupRules.TrialDays}-day free trial:{Environment.NewLine}{link}{Environment.NewLine}{Environment.NewLine}" +
                   "If you did not sign up, ignore this message and nothing will happen.";

        _ = Task.Run(async () =>
        {
            try
            {
                using var scope = scopeFactory.CreateScope();
                await scope.ServiceProvider.GetRequiredService<IEmailSender>().SendAsync(to, "Confirm your email to start your free trial", body, CancellationToken.None);
            }
            catch (Exception ex)
            {
                logger.LogError(ex, "The confirmation email could not be sent");
            }
        });
    }

    // The trial plan is created the first time it is needed. It is not offered for sale (inactive), so the back office
    // cannot pick it for a paying church; a church moves to a real plan when it pays.
    private async Task<Plan> TrialPlanAsync(CancellationToken ct)
    {
        var plan = await db.Plans.FirstOrDefaultAsync(p => p.Code == SignupRules.TrialPlanCode, ct);
        if (plan is not null) return plan;

        plan = new Plan
        {
            Code = SignupRules.TrialPlanCode,
            Name = "Free trial",
            Description = "Everything to try Overseer for three weeks, with a few free texts.",
            MaxMembers = 300,
            MaxUsers = 5,
            AllowMessaging = true,
            AllowCustomBranding = false,
            AllowCustomSenderId = false,
            MonthlySmsLimit = SignupRules.TrialSmsAllowance,
            IsActive = false,
            SortOrder = 0
        };
        db.Plans.Add(plan);
        await db.SaveChangesAsync(ct);
        return plan;
    }

    private async Task RemoveUnusedChurchAsync(Guid tenantId, CancellationToken ct)
    {
        try
        {
            await db.ChurchRoles.IgnoreQueryFilters().Where(r => r.TenantId == tenantId).ExecuteDeleteAsync(ct);
            await db.GivingTypes.IgnoreQueryFilters().Where(g => g.TenantId == tenantId).ExecuteDeleteAsync(ct);
            await db.Tenants.Where(t => t.Id == tenantId).ExecuteDeleteAsync(ct);
        }
        catch (Exception ex)
        {
            logger.LogWarning(ex, "Could not remove the church {TenantId} after a failed sign-up", tenantId);
        }
    }

    private void Audit(Guid tenantId, ApplicationUser user, string summary) =>
        activity.Write(new ActivityLog
        {
            At = Now,
            TenantId = tenantId,
            UserId = user.Id,
            UserName = user.FullName,
            Category = ActivityCategory.Auth,
            Level = ActivityLevel.Info,
            Summary = summary,
            TraceId = http.HttpContext?.TraceIdentifier,
            IpAddress = http.HttpContext?.Connection.RemoteIpAddress?.ToString()
        });
}
