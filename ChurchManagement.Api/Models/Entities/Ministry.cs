namespace ChurchManagement.Api.Models.Entities;

public class Ministry : BaseEntity, ITenantOwned
{
    public Guid TenantId { get; set; }

    public string Name { get; set; } = string.Empty;
    public string? Description { get; set; }
    public bool IsActive { get; set; } = true;

    public MinistryKind Kind { get; set; } = MinistryKind.Ministry;

    // For a special group: the day it is meant to finish. Informational; marking it complete is IsActive = false.
    public DateOnly? EndsOn { get; set; }

    public ICollection<MinistryMember> Members { get; set; } = [];
}

// A member's time in a ministry. Leaving sets LeftOn (history is kept);
// rejoining creates a new row.
public class MinistryMember : BaseEntity, ITenantOwned
{
    public Guid TenantId { get; set; }

    public Guid MinistryId { get; set; }
    public Ministry Ministry { get; set; } = null!;

    public Guid MemberId { get; set; }
    public Member Member { get; set; } = null!;

    public MinistryRole Role { get; set; } = MinistryRole.Volunteer;
    public DateOnly JoinedOn { get; set; }
    public DateOnly? LeftOn { get; set; }
}
