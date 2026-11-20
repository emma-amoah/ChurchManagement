using ChurchManagement.Api.Data;
using ChurchManagement.Api.Dtos;
using ChurchManagement.Api.Helpers;
using ChurchManagement.Api.Models;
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
    Task RequireMemberRoomAsync(CancellationToken ct);
    Task RequireUserRoomAsync(CancellationToken ct);

    /// <summary>Forget the cached answer after the platform administrator changed a plan or subscription.</summary>
    void Invalidate();
}

// Until the data carries a TenantId, "the current church" is the tenant marked IsDefault.
// With no such tenant (a fresh database before seeding) nothing is restricted, so the app never locks itself out.
public class EntitlementService(AppDbContext db, IMemoryCache cache, TimeProvider time) : IEntitlementService
{
    private const string CacheKey = "entitlements:default";

    public async Task<EntitlementsDto> GetAsync(CancellationToken ct)
    {
        if (cache.TryGetValue(CacheKey, out EntitlementsDto? cached) && cached is not null) return Copy(cached);

        var tenant = await db.Tenants.AsNoTracking().Include(t => t.Plan).FirstOrDefaultAsync(t => t.IsDefault, ct);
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
                MaxMembers = tenant.Plan.MaxMembers,
                MaxUsers = tenant.Plan.MaxUsers
            };
        }

        cache.Set(CacheKey, dto, TimeSpan.FromSeconds(30));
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
            throw new PlanLimitException("Your church's own name and logo are part of the Premium plan. Contact OVERSEER to upgrade.");
    }

    public async Task RequireMessagingAsync(CancellationToken ct)
    {
        if (!(await GetAsync(ct)).AllowMessaging)
            throw new PlanLimitException("Text messaging is not included in your plan. Contact OVERSEER to upgrade.");
    }

    public async Task RequireMemberRoomAsync(CancellationToken ct)
    {
        var e = await GetAsync(ct);
        if (e.MaxMembers is { } max && await db.Members.CountAsync(ct) >= max)
            throw new PlanLimitException($"Your plan allows up to {max} members. Contact OVERSEER to upgrade.");
    }

    public async Task RequireUserRoomAsync(CancellationToken ct)
    {
        var e = await GetAsync(ct);
        if (e.MaxUsers is { } max && await CountUsersAsync(ct) >= max)
            throw new PlanLimitException($"Your plan allows up to {max} user accounts. Contact OVERSEER to upgrade.");
    }

    public void Invalidate() => cache.Remove(CacheKey);

    // Platform administrators are not the church's users
    private Task<int> CountUsersAsync(CancellationToken ct) =>
        db.Users.CountAsync(u => !db.UserRoles.Any(ur =>
            ur.UserId == u.Id && db.Roles.Any(r => r.Id == ur.RoleId && r.Name == Roles.SuperAdmin)), ct);

    private static EntitlementsDto Copy(EntitlementsDto e) => new()
    {
        PlanCode = e.PlanCode, PlanName = e.PlanName, ChurchName = e.ChurchName, Status = e.Status,
        CurrentPeriodEnd = e.CurrentPeriodEnd, TrialEndsAt = e.TrialEndsAt, GraceEndsAt = e.GraceEndsAt,
        ReadOnly = e.ReadOnly, AllowMessaging = e.AllowMessaging, AllowCustomBranding = e.AllowCustomBranding,
        MaxMembers = e.MaxMembers, MaxUsers = e.MaxUsers
    };
}
