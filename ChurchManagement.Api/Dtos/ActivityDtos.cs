using System.ComponentModel.DataAnnotations;
using ChurchManagement.Api.Helpers;

namespace ChurchManagement.Api.Dtos;

public class ActivityLogQuery : PagedQuery
{
    public ActivityLogQuery() => PageSize = 50;

    // Leave out to see every church (and the platform itself)
    public Guid? TenantId { get; set; }
    public Guid? UserId { get; set; }

    [AllowedValues(null, "Info", "Warning", "Error")]
    public string? Level { get; set; }

    [AllowedValues(null, "Request", "Auth", "Data", "User", "System")]
    public string? Category { get; set; }

    // The "Support code" a user quotes from an error screen
    [StringLength(64)]
    public string? TraceId { get; set; }

    // Matches the summary, the path or the person's name
    [StringLength(100)]
    public string? Search { get; set; }

    // Only the last RetentionDays days exist; a wider range is simply cut to that
    public DateTime? From { get; set; }
    public DateTime? To { get; set; }
}

public class ActivityLogDto
{
    public Guid Id { get; set; }
    public DateTime At { get; set; }
    public Guid? TenantId { get; set; }
    public string? ChurchName { get; set; }
    public Guid? UserId { get; set; }
    public string? UserName { get; set; }
    public string Category { get; set; } = string.Empty;
    public string Level { get; set; } = string.Empty;
    public string Summary { get; set; } = string.Empty;
    public string? Method { get; set; }
    public string? Path { get; set; }
    public int? StatusCode { get; set; }
    public int? DurationMs { get; set; }
    public string? TraceId { get; set; }
}

public class ActivityLogDetailDto : ActivityLogDto
{
    public string? Route { get; set; }
    public string? IpAddress { get; set; }
    public string? UserAgent { get; set; }
    public string? Details { get; set; }
    // Other lines from the same request (e.g. the data changes made by a failed save)
    public IReadOnlyList<ActivityLogDto> Related { get; set; } = [];
}

public class ActivitySummaryDto
{
    public int RetentionDays { get; set; }
    public int Total { get; set; }
    public int Errors { get; set; }
    public int Warnings { get; set; }
    public int FailedSignIns { get; set; }
    public DateTime? LastActivityAt { get; set; }
    public IReadOnlyList<ActivityDayDto> Days { get; set; } = [];
    public IReadOnlyList<ActivityTroubleSpotDto> TroubleSpots { get; set; } = [];
}

public class ActivityDayDto
{
    public DateTime Date { get; set; }
    public int Total { get; set; }
    public int Errors { get; set; }
}

// An endpoint that keeps failing: the first place to look
public class ActivityTroubleSpotDto
{
    public string Route { get; set; } = string.Empty;
    public int Failures { get; set; }
    public int ServerErrors { get; set; }
    public DateTime LastAt { get; set; }
    public string? LastTraceId { get; set; }
}
