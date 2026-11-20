using ChurchManagement.Api.Models;

namespace ChurchManagement.Api.Models.Entities;

// One line in a member's status history (Visitor -> Active, Active -> Inactive...). Append-only: never edited or deleted.
// AppDbContext writes it automatically whenever a member is added or its MembershipStatus changes, so no service can forget.
// This is what lets the dashboard answer "how many active members did we have at the end of August?".
public class MembershipStatusChange : ITenantOwned
{
    public Guid TenantId { get; set; }

    public Guid Id { get; set; } = Guid.CreateVersion7();

    public Guid MemberId { get; set; }
    public Member Member { get; set; } = null!;

    // Null on the line written when the member was first added
    public MembershipStatus? FromStatus { get; set; }
    public MembershipStatus ToStatus { get; set; }

    // UTC. For the first line this is exactly the member's CreatedAt.
    public DateTime ChangedAt { get; set; }
    public Guid? ChangedBy { get; set; }
}
