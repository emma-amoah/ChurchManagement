namespace ChurchManagement.Api.Models.Entities;

public enum PlanRequestStatus { Pending = 1, Approved = 2, Declined = 3, Cancelled = 4 }

// A church asking to move to another plan. The platform administrator approves or declines it.
// A platform record (like TenantPayment), not church data: the church side always filters by TenantId itself.
public class PlanChangeRequest : BaseEntity
{
    public Guid TenantId { get; set; }
    public Guid PlanId { get; set; }                       // the plan asked for

    // Names as they were when asked, so the history still reads after a plan is renamed or deleted
    public string FromPlanName { get; set; } = string.Empty;
    public string PlanName { get; set; } = string.Empty;

    public PlanRequestStatus Status { get; set; } = PlanRequestStatus.Pending;
    public Guid? RequestedByUserId { get; set; }
    public DateTime? DecidedAt { get; set; }
    public string? DecisionNote { get; set; }              // why it was declined, shown to the church
}
