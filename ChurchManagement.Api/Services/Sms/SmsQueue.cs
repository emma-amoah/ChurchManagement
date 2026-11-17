using System.Threading.Channels;

namespace ChurchManagement.Api.Services.Sms;

// Hands broadcast ids from the request to the background worker, so a request never waits for hundreds of sends
public interface ISmsQueue
{
    void Enqueue(Guid broadcastId);
    IAsyncEnumerable<Guid> ReadAllAsync(CancellationToken ct);
}

public sealed class SmsQueue : ISmsQueue
{
    private readonly Channel<Guid> channel = Channel.CreateUnbounded<Guid>(new UnboundedChannelOptions { SingleReader = true });

    public void Enqueue(Guid broadcastId) => channel.Writer.TryWrite(broadcastId);

    public IAsyncEnumerable<Guid> ReadAllAsync(CancellationToken ct) => channel.Reader.ReadAllAsync(ct);
}
