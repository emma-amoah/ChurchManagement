using ChurchManagement.Api.Data;
using ChurchManagement.Api.Dtos;
using ChurchManagement.Api.Helpers;
using ChurchManagement.Api.Models;
using ChurchManagement.Api.Models.Entities;
using ChurchManagement.Api.Services.Sms;
using ChurchManagement.Api.Services.Tenancy;
using Microsoft.EntityFrameworkCore;

namespace ChurchManagement.Api.Services.Platform;

public interface IPlanRequestService
{
    // The church's side: its own plan, usage, the plans on offer and any waiting request
    Task<PlanOverviewDto> OverviewAsync(CancellationToken ct);
    Task<PlanOverviewDto> RequestAsync(string planCode, CancellationToken ct);
    Task<PlanOverviewDto> CancelAsync(CancellationToken ct);

    // The back office
    Task<IReadOnlyList<PlanRequestDto>> ListAsync(bool pendingOnly, CancellationToken ct);
    Task ApproveAsync(Guid id, CancellationToken ct);
    Task DeclineAsync(Guid id, string? reason, CancellationToken ct);

    // The back office changed a church's plan by hand: a waiting request for that same plan is now answered
    Task SettleAsync(Guid churchId, Guid planId, CancellationToken ct);
}

public class PlanRequestService(
    AppDbContext db,
    ITenantContext tenantContext,
    ICurrentUser currentUser,
    IEntitlementService entitlements,
    ISmsAllowanceService sms,
    IChurchNotifier notifier,
    TimeProvider time) : IPlanRequestService
{
    private const string PlansLink = "/settings?tab=plans";

    private DateTime Now => time.GetUtcNow().UtcDateTime;

    // ---------------- the church ----------------

    public async Task<PlanOverviewDto> OverviewAsync(CancellationToken ct)
    {
        var church = await MyChurchAsync(ct);
        var plans = await db.Plans.AsNoTracking().OrderBy(p => p.SortOrder).ThenBy(p => p.MonthlyPrice).ToListAsync(ct);
        var current = plans.FirstOrDefault(p => p.Id == church.PlanId);
        var allowance = await sms.GetAsync(ct);
        var pending = await db.PlanChangeRequests.AsNoTracking()
            .FirstOrDefaultAsync(r => r.TenantId == church.Id && r.Status == PlanRequestStatus.Pending, ct);

        return new PlanOverviewDto
        {
            CurrentPlanCode = current?.Code ?? string.Empty,
            CurrentPlanName = current?.Name ?? string.Empty,
            Status = SubscriptionRules.Effective(church, Now),
            TrialEndsAt = church.TrialEndsAt,
            CurrentPeriodEnd = church.CurrentPeriodEnd,
            Usage = new PlanUsageDto
            {
                Members = await db.Members.CountAsync(ct),
                MaxMembers = current?.MaxMembers,
                Users = await db.Users.CountAsync(u => u.TenantId == church.Id, ct),
                MaxUsers = current?.MaxUsers,
                AllowMessaging = current?.AllowMessaging ?? true,
                TextsThisMonth = allowance.UsedThisMonth,
                MaxTextsPerMonth = allowance.MonthlyLimit,
                TextCredit = allowance.WalletCredits
            },
            Plans = plans.Where(SignupRules.IsForSale).Select(PublicPlanDto.From).ToList(),
            Pending = pending is null
                ? null
                : new PendingPlanRequestDto
                {
                    PlanCode = plans.FirstOrDefault(p => p.Id == pending.PlanId)?.Code ?? string.Empty,
                    PlanName = pending.PlanName,
                    RequestedAt = pending.CreatedAt
                }
        };
    }

    public async Task<PlanOverviewDto> RequestAsync(string planCode, CancellationToken ct)
    {
        var church = await MyChurchAsync(ct);
        var code = planCode.Trim().ToLowerInvariant();
        var plan = await db.Plans.AsNoTracking().FirstOrDefaultAsync(p => p.Code == code, ct);
        if (plan is null || !SignupRules.IsForSale(plan)) throw new BadRequestException("That plan is not available. Choose another.");
        if (plan.Id == church.PlanId) throw new BadRequestException("Your church is already on this plan.");

        var pending = await db.PlanChangeRequests
            .FirstOrDefaultAsync(r => r.TenantId == church.Id && r.Status == PlanRequestStatus.Pending, ct);
        if (pending is not null)
        {
            if (pending.PlanId == plan.Id) return await OverviewAsync(ct); // asked already
            // One waiting request at a time: choosing another plan replaces it.
            // Saved first, because the database allows only one pending row for a church.
            pending.Status = PlanRequestStatus.Cancelled;
            pending.DecidedAt = Now;
            await db.SaveChangesAsync(ct);
        }

        var fromName = await db.Plans.AsNoTracking().Where(p => p.Id == church.PlanId).Select(p => p.Name).FirstOrDefaultAsync(ct);
        db.PlanChangeRequests.Add(new PlanChangeRequest
        {
            TenantId = church.Id,
            PlanId = plan.Id,
            FromPlanName = fromName ?? string.Empty,
            PlanName = plan.Name,
            RequestedByUserId = currentUser.UserId
        });
        await db.SaveChangesAsync(ct);
        return await OverviewAsync(ct);
    }

    public async Task<PlanOverviewDto> CancelAsync(CancellationToken ct)
    {
        var church = await MyChurchAsync(ct);
        var pending = await db.PlanChangeRequests
            .FirstOrDefaultAsync(r => r.TenantId == church.Id && r.Status == PlanRequestStatus.Pending, ct)
            ?? throw new NotFoundException("There is no waiting request to cancel.");
        pending.Status = PlanRequestStatus.Cancelled;
        pending.DecidedAt = Now;
        await db.SaveChangesAsync(ct);
        return await OverviewAsync(ct);
    }

    private async Task<Tenant> MyChurchAsync(CancellationToken ct)
    {
        var id = tenantContext.Require();
        return await db.Tenants.AsNoTracking().FirstOrDefaultAsync(t => t.Id == id, ct)
               ?? throw new NotFoundException("Church not found.");
    }

    // ---------------- the back office ----------------

    public async Task<IReadOnlyList<PlanRequestDto>> ListAsync(bool pendingOnly, CancellationToken ct)
    {
        var query = db.PlanChangeRequests.AsNoTracking();
        if (pendingOnly) query = query.Where(r => r.Status == PlanRequestStatus.Pending);
        // Waiting ones oldest first; the history newest first
        var ordered = pendingOnly ? query.OrderBy(r => r.CreatedAt) : query.OrderByDescending(r => r.CreatedAt);
        var rows = await ordered.Take(100).ToListAsync(ct);
        if (rows.Count == 0) return [];

        var churchIds = rows.Select(r => r.TenantId).Distinct().ToList();
        var userIds = rows.Where(r => r.RequestedByUserId != null).Select(r => r.RequestedByUserId!.Value).Distinct().ToList();
        var churches = await db.Tenants.AsNoTracking().Where(t => churchIds.Contains(t.Id)).ToDictionaryAsync(t => t.Id, ct);
        var plans = await db.Plans.AsNoTracking().ToDictionaryAsync(p => p.Id, ct);
        var users = await db.Users.AsNoTracking().Where(u => userIds.Contains(u.Id))
            .Select(u => new { u.Id, u.FullName, u.Email }).ToDictionaryAsync(u => u.Id, ct);

        var result = new List<PlanRequestDto>();
        foreach (var r in rows)
        {
            if (!churches.TryGetValue(r.TenantId, out var church)) continue; // the church was removed
            plans.TryGetValue(r.PlanId, out var plan);
            var user = r.RequestedByUserId is { } uid && users.TryGetValue(uid, out var found) ? found : null;
            result.Add(new PlanRequestDto
            {
                Id = r.Id,
                ChurchId = church.Id,
                ChurchName = church.Name,
                ChurchCode = church.Code,
                ChurchStatus = SubscriptionRules.Effective(church, Now),
                FromPlanName = r.FromPlanName,
                PlanName = r.PlanName,
                MonthlyPrice = plan?.MonthlyPrice,
                Currency = plan?.Currency ?? "GHS",
                Status = r.Status.ToString(),
                RequestedAt = r.CreatedAt,
                RequestedByName = user?.FullName,
                RequestedByEmail = user?.Email,
                DecidedAt = r.DecidedAt,
                DecisionNote = r.DecisionNote,
                Warnings = r.Status == PlanRequestStatus.Pending ? await WarningsAsync(church.Id, plan, ct) : []
            });
        }
        return result;
    }

    // The platform administrator has no church selected, so one church's rows are read by hand (filters off, deleted rows left out)
    private async Task<IReadOnlyList<string>> WarningsAsync(Guid churchId, Plan? plan, CancellationToken ct)
    {
        if (plan is null) return ["The plan asked for has been deleted. Decline this request."];

        var warnings = new List<string>();
        if (!plan.IsActive) warnings.Add($"{plan.Name} is switched off, so this cannot be approved.");
        if (plan.MaxMembers is { } maxMembers)
        {
            var members = await db.Members.IgnoreQueryFilters().CountAsync(m => m.TenantId == churchId && !m.IsDeleted, ct);
            if (members > maxMembers) warnings.Add($"{members} members, but {plan.Name} allows {maxMembers}.");
        }
        if (plan.MaxUsers is { } maxUsers)
        {
            var users = await db.Users.CountAsync(u => u.TenantId == churchId, ct);
            if (users > maxUsers) warnings.Add($"{users} user accounts, but {plan.Name} allows {maxUsers}.");
        }
        return warnings;
    }

    public async Task ApproveAsync(Guid id, CancellationToken ct)
    {
        var request = await WaitingAsync(id, ct);
        var plan = await db.Plans.FirstOrDefaultAsync(p => p.Id == request.PlanId, ct)
                   ?? throw new ConflictException("The plan asked for has been deleted. Decline this request.");
        if (!plan.IsActive) throw new ConflictException("That plan is switched off. Switch it on or decline the request.");
        var church = await db.Tenants.FirstOrDefaultAsync(t => t.Id == request.TenantId, ct)
                     ?? throw new NotFoundException("Church not found.");

        // Only the plan changes. The dates stay as they are: payments are still recorded by hand.
        church.PlanId = plan.Id;
        request.Status = PlanRequestStatus.Approved;
        request.DecidedAt = Now;
        await db.SaveChangesAsync(ct);
        entitlements.Invalidate();
        await TellApprovedAsync(request, ct);
    }

    public async Task DeclineAsync(Guid id, string? reason, CancellationToken ct)
    {
        var request = await WaitingAsync(id, ct);
        request.Status = PlanRequestStatus.Declined;
        request.DecidedAt = Now;
        request.DecisionNote = string.IsNullOrWhiteSpace(reason) ? null : reason.Trim();
        await db.SaveChangesAsync(ct);

        var body = $"Your request for plan change to {request.PlanName} was declined.";
        if (request.DecisionNote is not null) body += $" Reason: {request.DecisionNote}";
        await notifier.NotifyChurchAdminsAsync(request.TenantId, request.RequestedByUserId, NotificationType.Plan,
            "Plan change declined", body, PlansLink, ct);
    }

    public async Task SettleAsync(Guid churchId, Guid planId, CancellationToken ct)
    {
        var request = await db.PlanChangeRequests
            .FirstOrDefaultAsync(r => r.TenantId == churchId && r.PlanId == planId && r.Status == PlanRequestStatus.Pending, ct);
        if (request is null) return;
        request.Status = PlanRequestStatus.Approved;
        request.DecidedAt = Now;
        await db.SaveChangesAsync(ct);
        await TellApprovedAsync(request, ct);
    }

    private Task TellApprovedAsync(PlanChangeRequest request, CancellationToken ct) =>
        notifier.NotifyChurchAdminsAsync(request.TenantId, request.RequestedByUserId, NotificationType.Plan,
            "Plan change approved", $"Your church is now on the {request.PlanName} plan.", PlansLink, ct);

    private async Task<PlanChangeRequest> WaitingAsync(Guid id, CancellationToken ct)
    {
        var request = await db.PlanChangeRequests.FirstOrDefaultAsync(r => r.Id == id, ct)
                      ?? throw new NotFoundException("Request not found.");
        if (request.Status != PlanRequestStatus.Pending)
            throw new ConflictException($"This request is no longer waiting: it was {request.Status.ToString().ToLowerInvariant()}.");
        return request;
    }
}
