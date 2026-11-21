namespace ChurchManagement.Api.Models.Entities;

public enum ActivityCategory { Request = 1, Auth = 2, Data = 3, User = 4, System = 5 }

public enum ActivityLevel { Info = 1, Warning = 2, Error = 3 }

// One line of "what happened" for a church. Kept for a few days (ActivityLog:RetentionDays) so the platform
// administrator can follow what a church did before it ran into trouble.
// Not a BaseEntity on purpose: it is never edited or soft deleted, and it is not hidden by the church filter
// (only the platform administrator reads it, and always says which church they want).
public class ActivityLog
{
    public Guid Id { get; set; }
    public DateTime At { get; set; }

    // null = the platform itself (e.g. the SuperAdmin) or a request that belongs to no church
    public Guid? TenantId { get; set; }
    public Guid? UserId { get; set; }
    public string? UserName { get; set; }

    public ActivityCategory Category { get; set; }
    public ActivityLevel Level { get; set; }

    // Short sentence, e.g. "Created Member" or "Sign-in failed"
    public string Summary { get; set; } = string.Empty;

    // Requests only
    public string? Method { get; set; }
    public string? Path { get; set; }
    public string? Route { get; set; }   // the pattern, e.g. api/v{version}/members/{id:guid}: groups the same endpoint together
    public int? StatusCode { get; set; }
    public int? DurationMs { get; set; }

    // Same value as the "Support code" a user sees on an error screen
    public string? TraceId { get; set; }
    public string? IpAddress { get; set; }
    public string? UserAgent { get; set; }

    // Extra facts: the exception for errors, the ids and field names for data changes. Never request bodies or values.
    public string? Details { get; set; }
}
