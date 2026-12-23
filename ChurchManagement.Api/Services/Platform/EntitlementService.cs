using ChurchManagement.Api.Data;
using ChurchManagement.Api.Dtos;
using ChurchManagement.Api.Helpers;
using ChurchManagement.Api.Models;
using ChurchManagement.Api.Services.Tenancy;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Memory;

namespace ChurchManagement.Api.Services.Platform;

public interface IEntitlementService
{
    /// <summary>What the current church's plan allows. Cached for 30 seconds.</summary>
    Task<EntitlementsDto> GetAsync(CancellationToken ct);

    /// <summary>The same, with how much of the limits is used (for the Settings page).</summary>
    Task<EntitlementsDto> GetWithUsageAsync(CancellationToken ct);

    Task RequireBrandingAsync(CancellationToken ct);
    Task RequireMessagingAsync(CancellationToken ct);
    Task RequireCustomRolesAsync(CancellationToken ct);
    Task RequireMemberRoomAsync(CancellationToken ct);
    Task RequireUserRoomAsync(CancellationToken ct);

    /// <summary>Forget the cached answers after the platform administrator changed a plan or subscription.</summary>
    void Invalidate();
}

// "The current church" is the one the request is for (ITenantContext). With no church, or a church that cannot be found,
// nothing is restricted, so the app never locks itself out.
public class EntitlementService(AppDbContext db, IMemoryCache cache, TimeProvider time, ITenantContext tenantContext) : IEntitlementService
{
    private const string KeyPrefix = "entitlements:";

    // Answers are cached per church. A change by the platform administrator bumps this stamp, which makes every old answer unreachable.
    private static long _generation;

    private string CacheKey => $"{KeyPrefix}{Interlocked.Read(ref _generation)}:{tenantContext.TenantId:N}";

    public async Task<EntitlementsDto> GetAsync(CancellationToken ct)
    {
        var key = CacheKey;
        if (cache.TryGetValue(key, out EntitlementsDto? cached) && cached is not null) return Copy(cached);

        var churchId = tenantContext.TenantId;
        var tenant = tenantContext.HasTenant
            ? await db.Tenants.AsNoTracking().Include(t => t.Plan).FirstOrDefaultAsync(t => t.Id == churchId, ct)
            : null;
        var dto = new EntitlementsDto();
        if (tenant is not null)
        {
            var now = time.GetUtcNow().UtcDateTime;
            var effective = SubscriptionRules.Effective(tenant, now);
            dto = new EntitlementsDto
            {
                PlanCode = tenant.Plan.Code,
                PlanName = tenant.Plan.Name,
                ChurchName = tenant.Name,
                Status = effective,
                CurrentPeriodEnd = tenant.CurrentPeriodEnd,
                TrialEndsAt = tenant.TrialEndsAt,
                GraceEndsAt = tenant.CurrentPeriodEnd?.AddDays(SubscriptionRules.GraceDays),
                ReadOnly = SubscriptionRules.IsReadOnly(effective),
                AllowMessaging = tenant.Plan.AllowMessaging,
                AllowCustomBranding = tenant.Plan.AllowCustomBranding,
                AllowCustomRoles = tenant.Plan.AllowCustomRoles,
                MaxMembers = tenant.Plan.MaxMembers,
                MaxUsers = tenant.Plan.MaxUsers
            };
        }

        cache.Set(key, dto, TimeSpan.FromSeconds(30));
        return Copy(dto);
    }

    public async Task<EntitlementsDto> GetWithUsageAsync(CancellationToken ct)
    {
        var dto = await GetAsync(ct);
        dto.MemberCount = await db.Members.CountAsync(ct);
        dto.UserCount = await CountUsersAsync(ct);
        return dto;
    }

    public async Task RequireBrandingAsync(CancellationToken ct)
    {
        if (!(await GetAsync(ct)).AllowCustomBranding)
            throw new PlanLimitException("Your church's own name and logo are part of the Premium plan. Contact Overseer to upgrade.");
    }

    public async Task RequireCustomRolesAsync(CancellationToken ct)
    {
        if (!(await GetAsync(ct)).AllowCustomRoles)
            throw new PlanLimitException("Making your own roles is part of the Standard and Premium plans. Contact Overseer to upgrade.");
    }

    public async Task RequireMessagingAsync(CancellationToken ct)
    {
        if (!(await GetAsync(ct)).AllowMessaging)
            throw new PlanLimitException("Text messaging is not included in your plan. Contact Overseer to upgrade.");
    }

    public async Task RequireMemberRoomAsync(CancellationToken ct)
    {
        var e = await GetAsync(ct);
        if (e.MaxMembers is { } max && await db.Members.CountAsync(ct) >= max)
            throw new PlanLimitException($"Your plan allows up to {max} members. Contact Overseer to upgrade.");
    }

    public async Task RequireUserRoomAsync(CancellationToken ct)
    {
        var e = await GetAsync(ct);
        if (e.MaxUsers is { } max && await CountUsersAsync(ct) >= max)
            throw new PlanLimitException($"Your plan allows up to {max} staff accounts (members who only sign in to give or read do not count). Contact Overseer to upgrade.");
    }

    public void Invalidate() => Interlocked.Increment(ref _generation);

    // Only this church's staff accounts: plain Member accounts do not count (the platform account has no church)
    private Task<int> CountUsersAsync(CancellationToken ct) => StaffAccounts.CountAsync(db, tenantContext.TenantId, ct);

    private static EntitlementsDto Copy(EntitlementsDto e) => new()
    {
        PlanCode = e.PlanCode, PlanName = e.PlanName, ChurchName = e.ChurchName, Status = e.Status,
        CurrentPeriodEnd = e.CurrentPeriodEnd, TrialEndsAt = e.TrialEndsAt, GraceEndsAt = e.GraceEndsAt,
        ReadOnly = e.ReadOnly, AllowMessaging = e.AllowMessaging, AllowCustomBranding = e.AllowCustomBranding, AllowCustomRoles = e.AllowCustomRoles,
        MaxMembers = e.MaxMembers, MaxUsers = e.MaxUsers
    };
}
