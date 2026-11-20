using ChurchManagement.Api.Data;
using ChurchManagement.Api.Models;
using ChurchManagement.Api.Services.Tenancy;
using Microsoft.EntityFrameworkCore;

namespace ChurchManagement.Api.Services.Sms;

// Background worker: takes queued broadcasts one at a time and sends them.
// On start it also picks up broadcasts that were interrupted by a restart.
public sealed class SmsDispatcher(ISmsQueue queue, IServiceScopeFactory scopes, ILogger<SmsDispatcher> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken ct)
    {
        await Task.Yield(); // let the host finish starting (and the database initializer finish) first

        try
        {
            await using var scope = scopes.CreateAsyncScope();
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            // Across every church: there is no request here to say which one
            var unfinished = await db.SmsBroadcasts.IgnoreQueryFilters().AsNoTracking()
                .Where(b => !b.IsDeleted && b.Status != SmsBroadcastStatus.Completed && b.TenantId != Guid.Empty)
                .Select(b => new { b.TenantId, b.Id })
                .ToListAsync(ct);
            foreach (var b in unfinished) queue.Enqueue(b.TenantId, b.Id);
            if (unfinished.Count > 0) logger.LogInformation("Resuming {Count} unfinished SMS broadcast(s)", unfinished.Count);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            // e.g. the SMS tables do not exist yet because the migration has not been applied
            logger.LogWarning(ex, "Could not look for unfinished SMS broadcasts");
        }

        try
        {
            await foreach (var job in queue.ReadAllAsync(ct))
            {
                var id = job.BroadcastId;
                try
                {
                    await using var scope = scopes.CreateAsyncScope();
                    scope.ServiceProvider.GetRequiredService<ITenantContext>().Use(job.TenantId);
                    var processor = scope.ServiceProvider.GetRequiredService<SmsBroadcastProcessor>();
                    await processor.ProcessAsync(id, ct);
                }
                catch (Exception ex) when (ex is not OperationCanceledException)
                {
                    logger.LogError(ex, "Sending SMS broadcast {BroadcastId} failed", id);
                }
            }
        }
        catch (OperationCanceledException)
        {
            // shutting down
        }
    }
}
