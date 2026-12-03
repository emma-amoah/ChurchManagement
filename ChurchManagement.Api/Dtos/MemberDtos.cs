using System.ComponentModel.DataAnnotations;
using ChurchManagement.Api.Helpers;
using ChurchManagement.Api.Models;

namespace ChurchManagement.Api.Dtos;

public class MemberDto
{
    public Guid Id { get; set; }
    public string? MemberNumber { get; set; }
    public string FirstName { get; set; } = string.Empty;
    public string? OtherNames { get; set; }
    public string LastName { get; set; } = string.Empty;
    public string FullName { get; set; } = string.Empty;
    public Gender Gender { get; set; }
    public DateOnly? DateOfBirth { get; set; }
    public MaritalStatus MaritalStatus { get; set; }
    public string? Phone { get; set; }
    public string? Email { get; set; }
    public string? Address { get; set; }
    public MembershipStatus MembershipStatus { get; set; }
    public DateOnly? JoinDate { get; set; }
    public DateOnly? BaptismDate { get; set; }
    public Guid? HouseholdId { get; set; }
    public string? HouseholdName { get; set; }
    public HouseholdRole? HouseholdRole { get; set; }
    public Guid? UserId { get; set; }
    public bool HasPhoto { get; set; }
    public bool IsArchived { get; set; }

    // optimistic concurrency
    public string RowVersion { get; set; } = string.Empty;

    public AuditDto Audit { get; set; } = new();
}

public class MemberLookupDto
{
    public Guid Id { get; set; }
    public string FullName { get; set; } = string.Empty;
}

// Fields shared by create and update
public abstract class MemberWriteModel
{
    [Required, StringLength(80, MinimumLength = 1)]
    public string FirstName { get; set; } = string.Empty;

    [StringLength(80)]
    public string? OtherNames { get; set; }

    [Required, StringLength(80, MinimumLength = 1)]
    public string LastName { get; set; } = string.Empty;

    [Required, EnumDataType(typeof(Gender))]
    public Gender? Gender { get; set; }

    public DateOnly? DateOfBirth { get; set; }

    [EnumDataType(typeof(MaritalStatus))]
    public MaritalStatus MaritalStatus { get; set; } = MaritalStatus.Single;

    [RegularExpression(@"^\+?[0-9 ()\-]{7,20}$", ErrorMessage = "Phone must be 7-20 digits (spaces, dashes, brackets and a leading + are allowed).")]
    public string? Phone { get; set; }

    [EmailAddress, StringLength(256)]
    public string? Email { get; set; }

    [StringLength(300)]
    public string? Address { get; set; }

    [EnumDataType(typeof(MembershipStatus))]
    public MembershipStatus MembershipStatus { get; set; } = MembershipStatus.Active;

    public DateOnly? JoinDate { get; set; }
    public DateOnly? BaptismDate { get; set; }

    public Guid? HouseholdId { get; set; }

    [EnumDataType(typeof(HouseholdRole))]
    public HouseholdRole? HouseholdRole { get; set; }
}

public class CreateMemberRequest : MemberWriteModel;

public class UpdateMemberRequest : MemberWriteModel
{
    [Required]
    public string RowVersion { get; set; } = string.Empty;
}

public class UpdateMyProfileRequest
{
    [RegularExpression(@"^\+?[0-9 ()\-]{7,20}$", ErrorMessage = "Phone must be 7-20 digits (spaces, dashes, brackets and a leading + are allowed).")]
    public string? Phone { get; set; }

    [EmailAddress, StringLength(256)]
    public string? Email { get; set; }

    [StringLength(300)]
    public string? Address { get; set; }

    [Required]
    public string RowVersion { get; set; } = string.Empty;
}

public class LinkUserRequest
{
    [Required]
    public Guid UserId { get; set; }
}

public class MemberListQuery : PagedQuery
{
    [StringLength(100)]
    public string? Search { get; set; }

    public MembershipStatus? Status { get; set; }
    public Guid? HouseholdId { get; set; }

    // true = list archived (soft-deleted) members instead of live ones
    public bool Archived { get; set; }
}
