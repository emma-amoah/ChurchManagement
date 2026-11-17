using ChurchManagement.Api.Data;
using ChurchManagement.Api.Models;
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
            var unfinished = await db.SmsBroadcasts.AsNoTracking()
                .Where(b => b.Status != SmsBroadcastStatus.Completed)
                .Select(b => b.Id)
                .ToListAsync(ct);
            foreach (var id in unfinished) queue.Enqueue(id);
            if (unfinished.Count > 0) logger.LogInformation("Resuming {Count} unfinished SMS broadcast(s)", unfinished.Count);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            // e.g. the SMS tables do not exist yet because the migration has not been applied
            logger.LogWarning(ex, "Could not look for unfinished SMS broadcasts");
        }

        try
        {
            await foreach (var id in queue.ReadAllAsync(ct))
            {
                try
                {
                    await using var scope = scopes.CreateAsyncScope();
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
