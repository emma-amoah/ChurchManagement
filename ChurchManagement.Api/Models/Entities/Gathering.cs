namespace ChurchManagement.Api.Models.Entities;

// A service or meeting that attendance is taken for
public class Gathering : BaseEntity, ITenantOwned
{
    public Guid TenantId { get; set; }

    public string Title { get; set; } = string.Empty;
    public GatheringType Type { get; set; }
    public DateOnly Date { get; set; }
    public TimeOnly? StartTime { get; set; }
    public string? Location { get; set; }
    public string? Notes { get; set; }

    // Visitors are counted, not named
    public int VisitorCount { get; set; }

    public ICollection<AttendanceRecord> Attendance { get; set; } = [];
}

public class AttendanceRecord : BaseEntity, ITenantOwned
{
    public Guid TenantId { get; set; }

    public Guid GatheringId { get; set; }
    public Gathering Gathering { get; set; } = null!;

    public Guid MemberId { get; set; }
    public Member Member { get; set; } = null!;
}
