using System.Threading.Channels;

namespace ChurchManagement.Api.Services.Push;

public sealed record PushJob(Guid TenantId, IReadOnlyList<Guid> UserIds, string Title, string Body, string? Link, string Tag);

// Hands alerts from the request to the background worker (the same idea as the SMS queue)
public interface IPushQueue
{
    void Enqueue(PushJob job);
    IAsyncEnumerable<PushJob> ReadAllAsync(CancellationToken ct);
}

public sealed class PushQueue : IPushQueue
{
    private readonly Channel<PushJob> channel = Channel.CreateUnbounded<PushJob>(new UnboundedChannelOptions { SingleReader = true });

    public void Enqueue(PushJob job) => channel.Writer.TryWrite(job);

    public IAsyncEnumerable<PushJob> ReadAllAsync(CancellationToken ct) => channel.Reader.ReadAllAsync(ct);
}
