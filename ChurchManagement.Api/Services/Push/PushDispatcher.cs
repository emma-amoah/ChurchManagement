using ChurchManagement.Api.Services.Tenancy;

namespace ChurchManagement.Api.Services.Push;

// Background worker: takes queued alerts one at a time and sends them to the devices of the people named
public sealed class PushDispatcher(IPushQueue queue, IServiceScopeFactory scopes, ILogger<PushDispatcher> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken ct)
    {
        await Task.Yield();
        try
        {
            await foreach (var job in queue.ReadAllAsync(ct))
            {
                try
                {
                    await using var scope = scopes.CreateAsyncScope();
                    scope.ServiceProvider.GetRequiredService<ITenantContext>().Use(job.TenantId);
                    await scope.ServiceProvider.GetRequiredService<PushSender>().SendAsync(job, ct);
                }
                catch (Exception ex) when (ex is not OperationCanceledException)
                {
                    logger.LogError(ex, "Sending push alerts failed");
                }
            }
        }
        catch (OperationCanceledException)
        {
            // shutting down
        }
    }
}
