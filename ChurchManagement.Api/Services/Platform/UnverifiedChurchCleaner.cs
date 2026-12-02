using ChurchManagement.Api.Data;
using ChurchManagement.Api.Models.Entities;
using Microsoft.EntityFrameworkCore;

namespace ChurchManagement.Api.Services.Platform;

// Removes churches that signed up and never confirmed their email (see SignupRules.UnconfirmedKeepDays).
public interface IUnverifiedChurchCleaner
{
    // Returns how many churches were removed. Safe to run any time and any number of times.
    Task<int> CleanAsync(CancellationToken ct);
}

public class UnverifiedChurchCleaner(AppDbContext db, TimeProvider time, ILogger<UnverifiedChurchCleaner> log) : IUnverifiedChurchCleaner
{
    public async Task<int> CleanAsync(CancellationToken ct)
    {
        var now = time.GetUtcNow().UtcDateTime;
        var cutoff = now.AddDays(-SignupRules.UnconfirmedKeepDays);
        var candidates = await db.Tenants.AsNoTracking()
            .Where(t => t.Status == TenantStatus.Unverified && !t.IsDefault && t.CreatedAt <= cutoff)
            .Select(t => new { t.Id, t.Code })
            .ToListAsync(ct);

        var removed = 0;
        foreach (var c in candidates)
        {
            try
            {
                if (await RemoveAsync(c.Id, ct)) removed++;
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                // Left for the next run; one stubborn church must not stop the others
                log.LogWarning(ex, "Could not remove the unconfirmed church {Code}", c.Code);
            }
        }
        if (removed > 0) log.LogInformation("Removed {Count} church(es) that never confirmed their email", removed);
        return removed;
    }

    // Only a church nobody has used: no confirmed account and no members. Anything else is left for a person to look at.
    private async Task<bool> RemoveAsync(Guid id, CancellationToken ct)
    {
        if (await db.Users.AnyAsync(u => u.TenantId == id && u.EmailConfirmed, ct)) return false;
        if (await db.Members.IgnoreQueryFilters().AnyAsync(m => m.TenantId == id, ct)) return false;

        // The accounts' sign-in records go with them (their tables cascade from the account)
        await db.Users.Where(u => u.TenantId == id).ExecuteDeleteAsync(ct);
        await db.ChurchRoles.IgnoreQueryFilters().Where(r => r.TenantId == id).ExecuteDeleteAsync(ct);
        await db.GivingTypes.IgnoreQueryFilters().Where(g => g.TenantId == id).ExecuteDeleteAsync(ct);
        await db.ChurchProfiles.IgnoreQueryFilters().Where(p => p.TenantId == id).ExecuteDeleteAsync(ct);
        await db.ActivityLogs.Where(a => a.TenantId == id).ExecuteDeleteAsync(ct);
        await db.Tenants.Where(t => t.Id == id).ExecuteDeleteAsync(ct);
        return true;
    }
}

// Runs the cleanup once a day, starting a few minutes after the app starts.
public sealed class UnverifiedChurchCleanupWorker(IServiceScopeFactory scopes, ILogger<UnverifiedChurchCleanupWorker> log) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken ct)
    {
        try
        {
            await Task.Delay(TimeSpan.FromMinutes(5), ct);
            using var timer = new PeriodicTimer(TimeSpan.FromHours(24));
            do
            {
                try
                {
                    await using var scope = scopes.CreateAsyncScope();
                    await scope.ServiceProvider.GetRequiredService<IUnverifiedChurchCleaner>().CleanAsync(ct);
                }
                catch (Exception ex) when (ex is not OperationCanceledException)
                {
                    log.LogWarning(ex, "The cleanup of unconfirmed churches failed; it will try again tomorrow");
                }
            } while (await timer.WaitForNextTickAsync(ct));
        }
        catch (OperationCanceledException)
        {
            // shutting down
        }
    }
}
