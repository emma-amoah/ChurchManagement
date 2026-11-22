using ChurchManagement.Api.Data;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Memory;

namespace ChurchManagement.Api.Services;

// Is this account still allowed in? An access token is only a signed note, so on its own it stays valid until it expires
// (up to 15 minutes) even after an administrator deactivates the account. Every request asks this instead.
// The answer is remembered for a few seconds so it does not cost a database call each time, and it is forgotten
// the moment an administrator changes the account.
public interface IAccountStatus
{
    Task<bool> IsActiveAsync(Guid userId, CancellationToken ct);
    void Forget(Guid userId);
}

public class AccountStatus(AppDbContext db, IMemoryCache cache) : IAccountStatus
{
    private static readonly TimeSpan Remember = TimeSpan.FromSeconds(30);

    private static string Key(Guid userId) => $"account-active:{userId}";

    public async Task<bool> IsActiveAsync(Guid userId, CancellationToken ct)
    {
        if (cache.TryGetValue(Key(userId), out bool active)) return active;

        // An account that no longer exists counts as not active
        active = await db.Users.AsNoTracking()
            .Where(u => u.Id == userId)
            .Select(u => u.IsActive)
            .SingleOrDefaultAsync(ct);

        cache.Set(Key(userId), active, Remember);
        return active;
    }

    public void Forget(Guid userId) => cache.Remove(Key(userId));
}
