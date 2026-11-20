using ChurchManagement.Api.Data;
using ChurchManagement.Api.Models.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace ChurchManagement.Api.Services.Activity;

// Saves the queued lines in small batches, and removes lines older than the retention period.
public sealed class ActivityLogWriter(
    ActivityLogChannel channel,
    IServiceScopeFactory scopes,
    IOptions<ActivityLogOptions> options,
    TimeProvider time,
    ILogger<ActivityLogWriter> logger) : BackgroundService
{
    private const int BatchSize = 100;
    private static readonly TimeSpan PurgeEvery = TimeSpan.FromHours(1);

    protected override async Task ExecuteAsync(CancellationToken ct)
    {
        await Task.Yield(); // let the host (and the database initializer) finish starting first
        var nextPurge = DateTime.MinValue;

        try
        {
            while (await channel.Reader.WaitToReadAsync(ct))
            {
                // collect for a moment so a busy period becomes one insert, not many
                await Task.Delay(TimeSpan.FromMilliseconds(500), ct);

                var batch = new List<ActivityLog>(BatchSize);
                while (batch.Count < BatchSize && channel.Reader.TryRead(out var line)) batch.Add(line);
                if (batch.Count > 0) await SaveAsync(batch, ct);

                if (time.GetUtcNow().UtcDateTime >= nextPurge)
                {
                    await PurgeAsync(ct);
                    nextPurge = time.GetUtcNow().UtcDateTime.Add(PurgeEvery);
                }
            }
        }
        catch (OperationCanceledException)
        {
            // shutting down
        }
    }

    private async Task SaveAsync(List<ActivityLog> batch, CancellationToken ct)
    {
        try
        {
            await using var scope = scopes.CreateAsyncScope();
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            db.ActivityLogs.AddRange(batch);
            await db.SaveChangesAsync(ct);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            // e.g. the migration has not been applied yet. Losing log lines must never hurt the app.
            logger.LogWarning(ex, "Could not save {Count} activity log line(s)", batch.Count);
        }
    }

    private async Task PurgeAsync(CancellationToken ct)
    {
        try
        {
            var days = Math.Max(options.Value.RetentionDays, 1);
            var cutoff = time.GetUtcNow().UtcDateTime.AddDays(-days);
            await using var scope = scopes.CreateAsyncScope();
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            var removed = await db.ActivityLogs.Where(a => a.At < cutoff).ExecuteDeleteAsync(ct);
            if (removed > 0) logger.LogInformation("Removed {Count} activity log line(s) older than {Days} days", removed, days);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            logger.LogWarning(ex, "Could not remove old activity log lines");
        }
    }
}
