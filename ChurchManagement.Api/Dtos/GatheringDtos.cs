using System.ComponentModel.DataAnnotations;
using ChurchManagement.Api.Helpers;
using ChurchManagement.Api.Models;

namespace ChurchManagement.Api.Dtos;

public class GatheringDto
{
    public Guid Id { get; set; }
    public string Title { get; set; } = string.Empty;
    public GatheringType Type { get; set; }
    public DateOnly Date { get; set; }
    public TimeOnly? StartTime { get; set; }
    public string? Location { get; set; }
    public string? Notes { get; set; }
    public int MemberAttendanceCount { get; set; }
    public int VisitorCount { get; set; }
    public int TotalAttendance => MemberAttendanceCount + VisitorCount;
    public string RowVersion { get; set; } = string.Empty;
    public AuditDto Audit { get; set; } = new();
}

public abstract class GatheringWriteModel
{
    [Required, StringLength(150, MinimumLength = 2)]
    public string Title { get; set; } = string.Empty;

    [Required, EnumDataType(typeof(GatheringType))]
    public GatheringType? Type { get; set; }

    [Required]
    public DateOnly? Date { get; set; }

    public TimeOnly? StartTime { get; set; }

    [StringLength(150)]
    public string? Location { get; set; }

    [StringLength(500)]
    public string? Notes { get; set; }
}

public class CreateGatheringRequest : GatheringWriteModel;

public class UpdateGatheringRequest : GatheringWriteModel
{
    [Required]
    public string RowVersion { get; set; } = string.Empty;
}

public class GatheringListQuery : PagedQuery
{
    public DateOnly? From { get; set; }
    public DateOnly? To { get; set; }
    public GatheringType? Type { get; set; }
}

public class SetAttendanceRequest
{
    // list of members who were present. Anyone not listed is marked absent.
    [Required, MaxLength(2000)]
    public List<Guid> MemberIds { get; set; } = [];

    // current visitor count.
    [Range(0, 100000)]
    public int? VisitorCount { get; set; }

    [Required]
    public string RowVersion { get; set; } = string.Empty;
}

public class AttendanceResultDto
{
    public int MemberAttendanceCount { get; set; }
    public int VisitorCount { get; set; }
    public int Added { get; set; }
    public int Removed { get; set; }
    public string RowVersion { get; set; } = string.Empty;
}

public class AttendeeDto
{
    public Guid MemberId { get; set; }
    public string FullName { get; set; } = string.Empty;
    public DateTime MarkedAt { get; set; }
}

public class MyAttendanceDto
{
    public Guid GatheringId { get; set; }
    public string Title { get; set; } = string.Empty;
    public GatheringType Type { get; set; }
    public DateOnly Date { get; set; }
}
