using ChurchManagement.Api.Data;
using ChurchManagement.Api.Dtos;
using ChurchManagement.Api.Helpers;
using System.Security.Cryptography;
using ChurchManagement.Api.Models;
using ChurchManagement.Api.Models.Entities;
using ChurchManagement.Api.Services.Tenancy;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace ChurchManagement.Api.Services.Platform;

public interface IPlatformService
{
    Task<PlatformSummaryDto> SummaryAsync(CancellationToken ct);

    Task<IReadOnlyList<PlanDto>> ListPlansAsync(CancellationToken ct);
    Task<PlanDto> CreatePlanAsync(PlanRequest request, CancellationToken ct);
    Task<PlanDto> UpdatePlanAsync(Guid id, PlanRequest request, CancellationToken ct);
    Task DeletePlanAsync(Guid id, CancellationToken ct);

    Task<PagedResult<TenantListItemDto>> ListTenantsAsync(TenantListQuery query, CancellationToken ct);
    Task<TenantDto> GetTenantAsync(Guid id, CancellationToken ct);
    Task<TenantDto> CreateTenantAsync(CreateTenantRequest request, CancellationToken ct);
    Task<TenantDto> UpdateTenantAsync(Guid id, UpdateTenantRequest request, CancellationToken ct);
    Task<TenantDto> ChangePlanAsync(Guid id, ChangePlanRequest request, CancellationToken ct);
    Task<TenantDto> SetSmsSenderAsync(Guid id, SetSmsSenderRequest request, CancellationToken ct);
    Task<TenantDto> RecordPaymentAsync(Guid id, RecordPaymentRequest request, CancellationToken ct);
    Task<TenantDto> SuspendAsync(Guid id, string reason, CancellationToken ct);
    Task<TenantDto> ReactivateAsync(Guid id, CancellationToken ct);
    Task<TenantDto> CancelAsync(Guid id, string reason, CancellationToken ct);
}

public class PlatformService(
    AppDbContext db,
    IEntitlementService entitlements,
    ITenantProvisioner provisioner,
    UserManager<ApplicationUser> userManager,
    IAuthService auth,
    IOptions<SmsOptions> smsOptions,
    IPlanRequestService planRequests,
    TimeProvider time) : IPlatformService
{
    private DateTime Now => time.GetUtcNow().UtcDateTime;

    // ---------------- summary ----------------

    public async Task<PlatformSummaryDto> SummaryAsync(CancellationToken ct)
    {
        var now = Now;
        var tenants = await db.Tenants.AsNoTracking().Include(t => t.Plan).ToListAsync(ct);
        var effective = tenants.Select(t => (Tenant: t, Status: SubscriptionRules.Effective(t, now))).ToList();

        var recurring = effective
            .Where(x => x.Status is SubscriptionRules.Active or SubscriptionRules.PastDue)
            .Sum(x => SubscriptionRules.MonthlyEquivalent(x.Tenant.Plan, x.Tenant.BillingCycle));

        var soon = now.AddDays(14);
        var ending = effective
            .Where(x => (x.Status == SubscriptionRules.Trial && x.Tenant.TrialEndsAt <= soon) ||
                        (x.Status is SubscriptionRules.Active or SubscriptionRules.PastDue && x.Tenant.CurrentPeriodEnd is { } end && end <= soon))
            .OrderBy(x => x.Tenant.CurrentPeriodEnd ?? x.Tenant.TrialEndsAt)
            .Take(8)
            .Select(x => ToListItem(x.Tenant, x.Status))
            .ToList();

        var recent = await db.TenantPayments.AsNoTracking()
            .OrderByDescending(p => p.PaidAt).Take(6)
            .Select(p => new RecentPaymentDto { ChurchName = p.Tenant.Name, Amount = p.Amount, Currency = p.Currency, PaidAt = p.PaidAt })
            .ToListAsync(ct);

        return new PlatformSummaryDto
        {
            TotalChurches = tenants.Count,
            ByStatus = effective.GroupBy(x => x.Status).ToDictionary(g => g.Key, g => g.Count()),
            MonthlyRecurring = recurring,
            EndingSoon = ending,
            RecentPayments = recent
        };
    }

    // ---------------- plans ----------------

    public async Task<IReadOnlyList<PlanDto>> ListPlansAsync(CancellationToken ct)
    {
        var counts = await db.Tenants.AsNoTracking().GroupBy(t => t.PlanId)
            .Select(g => new { g.Key, Count = g.Count() }).ToDictionaryAsync(x => x.Key, x => x.Count, ct);
        var plans = await db.Plans.AsNoTracking().OrderBy(p => p.SortOrder).ThenBy(p => p.Name).ToListAsync(ct);
        return plans.Select(p => ToDto(p, counts.GetValueOrDefault(p.Id))).ToList();
    }

    public async Task<PlanDto> CreatePlanAsync(PlanRequest r, CancellationToken ct)
    {
        var code = r.Code?.Trim().ToLowerInvariant();
        if (string.IsNullOrEmpty(code)) throw new BadRequestException("A plan needs a code, for example \"premium\".");
        if (await db.Plans.AnyAsync(p => p.Code == code, ct)) throw new ConflictException("A plan with this code already exists.");

        var plan = new Plan { Code = code };
        Apply(plan, r);
        db.Plans.Add(plan);
        await db.SaveChangesAsync(ct);
        return ToDto(plan, 0);
    }

    public async Task<PlanDto> UpdatePlanAsync(Guid id, PlanRequest r, CancellationToken ct)
    {
        var plan = await db.Plans.FirstOrDefaultAsync(p => p.Id == id, ct) ?? throw new NotFoundException("Plan not found.");
        Apply(plan, r);
        await db.SaveChangesAsync(ct);
        entitlements.Invalidate(); // churches on this plan see the change within seconds
        return ToDto(plan, await db.Tenants.CountAsync(t => t.PlanId == id, ct));
    }

    public async Task DeletePlanAsync(Guid id, CancellationToken ct)
    {
        var plan = await db.Plans.FirstOrDefaultAsync(p => p.Id == id, ct) ?? throw new NotFoundException("Plan not found.");
        if (plan.Code == SignupRules.TrialPlanCode)
            throw new ConflictException("Sign-up uses the free trial plan, so it cannot be deleted.");

        var churches = await db.Tenants.CountAsync(t => t.PlanId == id, ct);
        if (churches > 0)
            throw new ConflictException($"{churches} {(churches == 1 ? "church is" : "churches are")} on the {plan.Name} plan. Move them to another plan first.");
        if (await db.PlanChangeRequests.AnyAsync(r => r.PlanId == id && r.Status == PlanRequestStatus.Pending, ct))
            throw new ConflictException($"A church is waiting to move to the {plan.Name} plan. Approve or decline that request first.");

        db.Plans.Remove(plan); // soft delete: its code becomes free again
        await db.SaveChangesAsync(ct);
        entitlements.Invalidate();
    }

    private static void Apply(Plan p, PlanRequest r)
    {
        p.Name = r.Name.Trim();
        p.Description = string.IsNullOrWhiteSpace(r.Description) ? null : r.Description.Trim();
        p.MonthlyPrice = r.MonthlyPrice;
        p.YearlyPrice = r.YearlyPrice;
        p.IntroPrice = r.IntroPrice;
        p.IntroMonths = r.IntroPrice is null ? null : r.IntroMonths;
        p.MaxMembers = r.MaxMembers;
        p.MaxUsers = r.MaxUsers;
        p.AllowMessaging = r.AllowMessaging;
        p.AllowCustomBranding = r.AllowCustomBranding;
        p.AllowCustomRoles = r.AllowCustomRoles;
        p.AllowCustomSenderId = r.AllowCustomSenderId;
        p.MonthlySmsLimit = r.MonthlySmsLimit;
        p.IsActive = r.IsActive;
        p.SortOrder = r.SortOrder;
    }

    // ---------------- churches ----------------

    public async Task<PagedResult<TenantListItemDto>> ListTenantsAsync(TenantListQuery q, CancellationToken ct)
    {
        var tenants = db.Tenants.AsNoTracking().Include(t => t.Plan).AsQueryable();
        if (!string.IsNullOrWhiteSpace(q.Search))
        {
            var term = q.Search.Trim();
            tenants = tenants.Where(t => t.Name.Contains(term) || t.Code.Contains(term) ||
                                         (t.Town != null && t.Town.Contains(term)) || (t.Region != null && t.Region.Contains(term)) || (t.ContactEmail != null && t.ContactEmail.Contains(term)));
        }

        // The status people see depends on today's date, so it is worked out in memory.
        // A platform has hundreds of churches, not millions, so this is fine.
        var all = await tenants.OrderBy(t => t.Name).ToListAsync(ct);
        var now = Now;
        var rows = all.Select(t => ToListItem(t, SubscriptionRules.Effective(t, now))).ToList();
        if (!string.IsNullOrEmpty(q.Status)) rows = rows.Where(r => r.EffectiveStatus == q.Status).ToList();

        return new PagedResult<TenantListItemDto>
        {
            Items = rows.Skip(q.Skip).Take(q.Take).ToList(),
            Page = q.Page,
            PageSize = q.Take,
            TotalCount = rows.Count
        };
    }

    public Task<TenantDto> GetTenantAsync(Guid id, CancellationToken ct) => LoadDtoAsync(id, ct);

    public async Task<TenantDto> CreateTenantAsync(CreateTenantRequest r, CancellationToken ct)
    {
        var code = r.Code.Trim().ToLowerInvariant();
        if (await db.Tenants.AnyAsync(t => t.Code == code, ct)) throw new ConflictException("This church code is already taken.");

        var plan = await ActivePlanAsync(r.PlanId, ct);

        // Checked before anything is saved, so a taken email never leaves a church without its administrator
        var adminEmail = Clean(r.AdminEmail);
        if (adminEmail is not null && await userManager.FindByEmailAsync(adminEmail) is not null)
            throw new ConflictException("An account with the administrator's email already exists.");

        var now = Now;
        var tenant = new Tenant
        {
            Name = r.Name.Trim(),
            Code = code,
            ContactName = Clean(r.ContactName),
            ContactEmail = Clean(r.ContactEmail),
            ContactPhone = Clean(r.ContactPhone),
            Notes = Clean(r.Notes),
            PlanId = plan.Id,
            BillingCycle = Enum.Parse<BillingCycle>(r.BillingCycle),
            Status = r.TrialDays > 0 ? TenantStatus.Trial : TenantStatus.Active,
            TrialEndsAt = r.TrialDays > 0 ? now.AddDays(r.TrialDays) : null,
            // Without a trial and without a payment there is nothing paid for yet: it starts already due
            CurrentPeriodEnd = r.TrialDays > 0 ? null : now,
            MemberIdPrefix = ChurchDetailRules.Prefix(r.MemberIdPrefix, r.Name.Trim())
        };
        ChurchDetailRules.Apply(tenant, r.FoundedOn, r.Region, r.Town, r.Area, required: false, DateOnly.FromDateTime(now));
        db.Tenants.Add(tenant);
        await db.SaveChangesAsync(ct);

        await provisioner.ProvisionAsync(tenant.Id, ct);
        if (adminEmail is not null) await InviteFirstAdministratorAsync(tenant, adminEmail, Clean(r.AdminFullName), ct);

        return await LoadDtoAsync(tenant.Id, ct);
    }

    // Creates the church's first administrator with a password nobody knows, then emails a link to set their own.
    private async Task InviteFirstAdministratorAsync(Tenant tenant, string email, string? fullName, CancellationToken ct)
    {
        var user = new ApplicationUser
        {
            Id = Guid.CreateVersion7(),
            UserName = email,
            Email = email,
            EmailConfirmed = true,
            FullName = fullName ?? tenant.ContactName ?? "Church Administrator",
            IsActive = true,
            CreatedAt = Now,
            TenantId = tenant.Id,
            // The church's roles were set up just before (ProvisionAsync); there is no church in use here, so look it up by church id
            ChurchRoleId = await db.ChurchRoles.IgnoreQueryFilters()
                .Where(r => r.TenantId == tenant.Id && r.IsSystem && r.Name == Roles.Admin && !r.IsDeleted)
                .Select(r => (Guid?)r.Id).FirstOrDefaultAsync(ct)
        };

        // Long random value that meets the password rules; it is never shown or stored anywhere else
        var throwAway = "Aa1!" + Convert.ToHexString(RandomNumberGenerator.GetBytes(16));
        var create = await userManager.CreateAsync(user, throwAway);
        if (!create.Succeeded)
            throw new BadRequestException("The church was created, but its administrator could not be: " +
                                          string.Join(" ", create.Errors.Select(e => e.Description)));
        await userManager.AddToRoleAsync(user, Roles.Admin);

        // Same email as "forgot password": a link that lets them choose their own password
        await auth.ForgotPasswordAsync(email, ct);
    }

    public async Task<TenantDto> UpdateTenantAsync(Guid id, UpdateTenantRequest r, CancellationToken ct)
    {
        var t = await FindAsync(id, ct);
        t.Name = r.Name.Trim();
        t.ContactName = Clean(r.ContactName);
        t.ContactEmail = Clean(r.ContactEmail);
        t.ContactPhone = Clean(r.ContactPhone);
        t.Notes = Clean(r.Notes);
        ChurchDetailRules.Apply(t, r.FoundedOn, r.Region, r.Town, r.Area, required: false, DateOnly.FromDateTime(Now));
        await db.SaveChangesAsync(ct);
        entitlements.Invalidate();
        return await LoadDtoAsync(id, ct);
    }

    public async Task<TenantDto> ChangePlanAsync(Guid id, ChangePlanRequest r, CancellationToken ct)
    {
        var t = await FindAsync(id, ct);
        var plan = await ActivePlanAsync(r.PlanId, ct);
        t.PlanId = plan.Id;
        t.BillingCycle = Enum.Parse<BillingCycle>(r.BillingCycle);
        await db.SaveChangesAsync(ct);
        entitlements.Invalidate();
        await planRequests.SettleAsync(id, plan.Id, ct);
        return await LoadDtoAsync(id, ct);
    }

    public async Task<TenantDto> SetSmsSenderAsync(Guid id, SetSmsSenderRequest r, CancellationToken ct)
    {
        var t = await db.Tenants.Include(x => x.Plan).FirstOrDefaultAsync(x => x.Id == id, ct)
                ?? throw new NotFoundException("Church not found.");

        var sender = Clean(r.SenderId);
        if (sender is null)
        {
            t.SmsSenderId = null;
            t.SmsSenderApproved = false;
        }
        else
        {
            // A church's own sender ID is part of the plan: change the plan first if it is not included
            if (!t.Plan.AllowCustomSenderId)
                throw new BadRequestException($"The {t.Plan.Name} plan does not include a custom sender ID. Change the church to a plan that does, or switch it on for this plan.");
            if (string.Equals(sender, smsOptions.Value.SenderId?.Trim(), StringComparison.OrdinalIgnoreCase))
                throw new ConflictException("That is the platform's default sender ID. Churches without their own ID already use it.");
            if (await db.Tenants.AnyAsync(x => x.Id != id && x.SmsSenderId == sender, ct))
                throw new ConflictException("Another church already uses this sender ID.");

            t.SmsSenderId = sender;
            t.SmsSenderApproved = r.Approved;
        }

        await db.SaveChangesAsync(ct);
        return await LoadDtoAsync(id, ct);
    }

    public async Task<TenantDto> RecordPaymentAsync(Guid id, RecordPaymentRequest r, CancellationToken ct)
    {
        var t = await db.Tenants.Include(x => x.Plan).FirstOrDefaultAsync(x => x.Id == id, ct)
                ?? throw new NotFoundException("Church not found.");
        if (t.Status == TenantStatus.Suspended)
            throw new ConflictException("This church is suspended. Reactivate it before recording a payment.");

        var now = Now;
        // Paying early adds on to the end of the current period; paying late starts from today
        var start = t.CurrentPeriodEnd is { } end && end > now ? end : now;
        var newEnd = SubscriptionRules.AddPeriods(start, t.BillingCycle, r.Periods);

        t.CurrentPeriodEnd = newEnd;
        t.Status = TenantStatus.Active;
        t.TrialEndsAt = null;
        t.SuspendedReason = null;

        db.TenantPayments.Add(new TenantPayment
        {
            TenantId = t.Id,
            Amount = r.Amount,
            Currency = t.Plan.Currency,
            Method = Enum.Parse<TenantPaymentMethod>(r.Method),
            Reference = Clean(r.Reference),
            PaidAt = r.PaidAt ?? now,
            BillingCycle = t.BillingCycle,
            PeriodStart = start,
            PeriodEnd = newEnd,
            Note = Clean(r.Note)
        });
        await db.SaveChangesAsync(ct);
        entitlements.Invalidate();
        return await LoadDtoAsync(id, ct);
    }

    public async Task<TenantDto> SuspendAsync(Guid id, string reason, CancellationToken ct)
    {
        var t = await FindAsync(id, ct);
        t.Status = TenantStatus.Suspended;
        t.SuspendedReason = reason.Trim();
        await db.SaveChangesAsync(ct);
        entitlements.Invalidate();
        return await LoadDtoAsync(id, ct);
    }

    public async Task<TenantDto> ReactivateAsync(Guid id, CancellationToken ct)
    {
        var t = await FindAsync(id, ct);
        if (t.Status is not (TenantStatus.Suspended or TenantStatus.Cancelled))
            throw new ConflictException("This church is not suspended or cancelled.");

        // Back to Active. If the paid period has run out, it shows as past due until a payment is recorded.
        t.Status = TenantStatus.Active;
        t.SuspendedReason = null;
        await db.SaveChangesAsync(ct);
        entitlements.Invalidate();
        return await LoadDtoAsync(id, ct);
    }

    public async Task<TenantDto> CancelAsync(Guid id, string reason, CancellationToken ct)
    {
        var t = await FindAsync(id, ct);
        t.Status = TenantStatus.Cancelled;
        t.SuspendedReason = reason.Trim();
        await db.SaveChangesAsync(ct);
        entitlements.Invalidate();
        return await LoadDtoAsync(id, ct);
    }

    // ---------------- helpers ----------------

    private async Task<Tenant> FindAsync(Guid id, CancellationToken ct) =>
        await db.Tenants.FirstOrDefaultAsync(t => t.Id == id, ct) ?? throw new NotFoundException("Church not found.");

    private async Task<Plan> ActivePlanAsync(Guid id, CancellationToken ct)
    {
        var plan = await db.Plans.FirstOrDefaultAsync(p => p.Id == id, ct) ?? throw new BadRequestException("That plan does not exist.");
        if (!plan.IsActive) throw new BadRequestException("That plan is switched off. Choose another.");
        return plan;
    }

    private async Task<TenantDto> LoadDtoAsync(Guid id, CancellationToken ct)
    {
        var t = await db.Tenants.AsNoTracking().Include(x => x.Plan).Include(x => x.Payments)
                    .FirstOrDefaultAsync(x => x.Id == id, ct) ?? throw new NotFoundException("Church not found.");
        var item = ToListItem(t, SubscriptionRules.Effective(t, Now));
        var paidMonths = PlanPricing.MonthsPaid(t.Payments);
        return new TenantDto
        {
            PaidMonths = paidMonths,
            NextMonthlyPrice = PlanPricing.PriceForPaidMonth(t.Plan, paidMonths + 1),
            IntroMonthsLeft = PlanPricing.IntroMonthsLeft(t.Plan, paidMonths),
            Id = item.Id, Name = item.Name, Code = item.Code, PlanCode = item.PlanCode, PlanName = item.PlanName,
            BillingCycle = item.BillingCycle, Status = item.Status, EffectiveStatus = item.EffectiveStatus,
            CurrentPeriodEnd = item.CurrentPeriodEnd, TrialEndsAt = item.TrialEndsAt, ContactName = item.ContactName,
            ContactEmail = item.ContactEmail, IsDefault = item.IsDefault, CreatedAt = item.CreatedAt,
            FoundedOn = item.FoundedOn, Region = item.Region, Town = item.Town, Area = t.Area, MemberIdPrefix = t.MemberIdPrefix,
            Structure = t.Structure, ParentDenomination = t.ParentDenomination, ContactRole = t.ContactRole,
            AuthorityConfirmedAt = t.AuthorityConfirmedAt,
            PlanId = t.PlanId, ContactPhone = t.ContactPhone, Notes = t.Notes, SuspendedReason = t.SuspendedReason,
            SmsSenderId = t.SmsSenderId, SmsSenderApproved = t.SmsSenderApproved,
            PlanAllowsCustomSenderId = t.Plan.AllowCustomSenderId, PlanMonthlySmsLimit = t.Plan.MonthlySmsLimit,
            SmsUsedThisMonth = await SmsUsedThisMonthAsync(id, ct), SmsCredits = t.SmsCredits,
            Payments = t.Payments.OrderByDescending(p => p.PaidAt).Select(p => new PaymentDto
            {
                Id = p.Id, Amount = p.Amount, Currency = p.Currency, Method = p.Method.ToString(), Reference = p.Reference,
                PaidAt = p.PaidAt, BillingCycle = p.BillingCycle.ToString(), PeriodStart = p.PeriodStart, PeriodEnd = p.PeriodEnd, Note = p.Note
            }).ToList()
        };
    }

    // The platform administrator has no church selected, so this reads one church's texts by hand (filters off, deleted rows left out)
    private async Task<int> SmsUsedThisMonthAsync(Guid churchId, CancellationToken ct)
    {
        var monthStart = new DateTime(Now.Year, Now.Month, 1, 0, 0, 0, DateTimeKind.Utc);
        return await db.SmsRecipients.IgnoreQueryFilters().AsNoTracking()
            .Where(r => r.TenantId == churchId && !r.IsDeleted && r.CreatedAt >= monthStart && r.Status != SmsRecipientStatus.Failed)
            .SumAsync(r => (int?)r.Segments, ct) ?? 0;
    }

    private static TenantListItemDto ToListItem(Tenant t, string effective) => new()
    {
        Id = t.Id, Name = t.Name, Code = t.Code, PlanCode = t.Plan.Code, PlanName = t.Plan.Name,
        BillingCycle = t.BillingCycle.ToString(), Status = t.Status.ToString(), EffectiveStatus = effective,
        CurrentPeriodEnd = t.CurrentPeriodEnd, TrialEndsAt = t.TrialEndsAt, ContactName = t.ContactName,
        ContactEmail = t.ContactEmail, IsDefault = t.IsDefault, CreatedAt = t.CreatedAt,
        FoundedOn = t.FoundedOn, Region = t.Region, Town = t.Town
    };

    private static PlanDto ToDto(Plan p, int churches) => new()
    {
        Id = p.Id, Code = p.Code, Name = p.Name, Description = p.Description, MonthlyPrice = p.MonthlyPrice,
        YearlyPrice = p.YearlyPrice, IntroPrice = p.IntroPrice, IntroMonths = p.IntroMonths, Currency = p.Currency, MaxMembers = p.MaxMembers, MaxUsers = p.MaxUsers,
        AllowMessaging = p.AllowMessaging, AllowCustomBranding = p.AllowCustomBranding, AllowCustomRoles = p.AllowCustomRoles, IsActive = p.IsActive,
        AllowCustomSenderId = p.AllowCustomSenderId, MonthlySmsLimit = p.MonthlySmsLimit,
        SortOrder = p.SortOrder, ChurchCount = churches
    };

    private static string? Clean(string? s) => string.IsNullOrWhiteSpace(s) ? null : s.Trim();
}
