namespace ChurchManagement.Api.Models.Entities;

public class Member : BaseEntity, ITenantOwned
{
    public Guid TenantId { get; set; }

    // "CT 6784577". Given when the member is added and never changed.
    public string? MemberNumber { get; set; }

    public string FirstName { get; set; } = string.Empty;
    public string? OtherNames { get; set; }
    public string LastName { get; set; } = string.Empty;

    public Gender Gender { get; set; }
    public DateOnly? DateOfBirth { get; set; }
    public MaritalStatus MaritalStatus { get; set; } = MaritalStatus.Single;

    public string? Phone { get; set; }
    public string? Email { get; set; }
    public string? Address { get; set; }

    public MembershipStatus MembershipStatus { get; set; } = MembershipStatus.Active;
    public DateOnly? JoinDate { get; set; }
    public DateOnly? BaptismDate { get; set; }

    public Guid? HouseholdId { get; set; }
    public Household? Household { get; set; }
    public HouseholdRole? HouseholdRole { get; set; }

    // The login account of this member, if they have one
    public Guid? UserId { get; set; }

    public string? PhotoFileName { get; set; }
    public string? PhotoContentType { get; set; }

    public string FullName => BuildFullName(FirstName, OtherNames, LastName);

    public static string BuildFullName(string first, string? other, string last) =>
        string.Join(' ', new[] { first, other, last }.Where(s => !string.IsNullOrWhiteSpace(s)));
}
