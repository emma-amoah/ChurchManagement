using System.Threading.Channels;

namespace ChurchManagement.Api.Services.Sms;

// One broadcast to send, and the church it belongs to (the background worker has no request to take that from)
public readonly record struct SmsJob(Guid TenantId, Guid BroadcastId);

// Hands broadcasts from the request to the background worker, so a request never waits for hundreds of sends
public interface ISmsQueue
{
    void Enqueue(Guid tenantId, Guid broadcastId);
    IAsyncEnumerable<SmsJob> ReadAllAsync(CancellationToken ct);
}

public sealed class SmsQueue : ISmsQueue
{
    private readonly Channel<SmsJob> channel = Channel.CreateUnbounded<SmsJob>(new UnboundedChannelOptions { SingleReader = true });

    public void Enqueue(Guid tenantId, Guid broadcastId) => channel.Writer.TryWrite(new SmsJob(tenantId, broadcastId));

    public IAsyncEnumerable<SmsJob> ReadAllAsync(CancellationToken ct) => channel.Reader.ReadAllAsync(ct);
}
