using ChurchManagement.Api.Data;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Memory;

namespace ChurchManagement.Api.Services.Tenancy;

public record TenantInfo(Guid Id, string Code, string Name, bool IsDefault);

// Looks a church up by the code people type at sign-in. Cached briefly: it runs on every anonymous request.
public interface ITenantDirectory
{
    Task<TenantInfo?> FindByCodeAsync(string code, CancellationToken ct);

    /// <summary>The church that existed before OVERSEER served several. Used when no code is given.</summary>
    Task<TenantInfo?> GetDefaultAsync(CancellationToken ct);

    void Forget();
}

public class TenantDirectory(AppDbContext db, IMemoryCache cache) : ITenantDirectory
{
    private static readonly TimeSpan Ttl = TimeSpan.FromMinutes(2);
    private const string DefaultKey = "tenant:default";
    private static readonly object NoTenant = new();

    public Task<TenantInfo?> FindByCodeAsync(string code, CancellationToken ct)
    {
        var key = code.Trim().ToLowerInvariant();
        return CachedAsync($"tenant:code:{key}", () => db.Tenants.AsNoTracking().Where(t => t.Code == key), ct);
    }

    public Task<TenantInfo?> GetDefaultAsync(CancellationToken ct) =>
        CachedAsync(DefaultKey, () => db.Tenants.AsNoTracking().Where(t => t.IsDefault), ct);

    private async Task<TenantInfo?> CachedAsync(string key, Func<IQueryable<Models.Entities.Tenant>> query, CancellationToken ct)
    {
        if (cache.TryGetValue(key, out object? hit))
            return hit as TenantInfo;

        var found = await query().Select(t => new TenantInfo(t.Id, t.Code, t.Name, t.IsDefault)).FirstOrDefaultAsync(ct);
        cache.Set(key, (object?)found ?? NoTenant, found is null ? TimeSpan.FromSeconds(20) : Ttl);
        return found;
    }

    // Codes are cached per code, so a renamed or removed church can take up to two minutes to disappear. That is fine for sign-in.
    public void Forget() => cache.Remove(DefaultKey);
}
