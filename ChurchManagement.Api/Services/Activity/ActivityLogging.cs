using System.Threading.Channels;
using ChurchManagement.Api.Models.Entities;

namespace ChurchManagement.Api.Services.Activity;

public class ActivityLogOptions
{
    public const string SectionName = "ActivityLog";

    public bool Enabled { get; set; } = true;
    public int RetentionDays { get; set; } = 7;

    // Reads (GET) are very frequent. By default only slow or failed ones are kept; turn on to keep every one.
    public bool LogReads { get; set; }
    public int SlowRequestMs { get; set; } = 1500;
}

// Where the rest of the app drops activity lines. Never waits for the database and never throws,
// so logging can not slow a request down or break it.
public interface IActivityLog
{
    void Write(ActivityLog entry);
}

public sealed class ActivityLogChannel : IActivityLog
{
    private readonly Channel<ActivityLog> _channel = Channel.CreateBounded<ActivityLog>(
        new BoundedChannelOptions(5000) { FullMode = BoundedChannelFullMode.DropWrite, SingleReader = true });

    public ChannelReader<ActivityLog> Reader => _channel.Reader;

    public void Write(ActivityLog entry)
    {
        if (entry.Id == Guid.Empty) entry.Id = Guid.CreateVersion7();
        Trim(entry);
        _channel.Writer.TryWrite(entry); // dropped when 5000 are waiting: better than slowing the app
    }

    private static void Trim(ActivityLog e)
    {
        e.Summary = Cut(e.Summary, 300)!;
        e.UserName = Cut(e.UserName, 120);
        e.Path = Cut(e.Path, 300);
        e.Route = Cut(e.Route, 300);
        e.UserAgent = Cut(e.UserAgent, 200);
        e.Details = Cut(e.Details, 4000);
    }

    private static string? Cut(string? value, int max) =>
        value is null || value.Length <= max ? value : value[..max];
}
