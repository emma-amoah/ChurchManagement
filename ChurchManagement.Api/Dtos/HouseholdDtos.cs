using System.ComponentModel.DataAnnotations;
using ChurchManagement.Api.Helpers;
using ChurchManagement.Api.Models;

namespace ChurchManagement.Api.Dtos;

public class HouseholdMemberDto
{
    public Guid Id { get; set; }
    public string FullName { get; set; } = string.Empty;
    public HouseholdRole? HouseholdRole { get; set; }
}

public class HouseholdDto
{
    public Guid Id { get; set; }
    public string Name { get; set; } = string.Empty;
    public string? Address { get; set; }
    public string? Phone { get; set; }
    public int MemberCount { get; set; }

    // Filled on the single-household endpoint only
    public IReadOnlyList<HouseholdMemberDto>? Members { get; set; }

    public string RowVersion { get; set; } = string.Empty;
    public AuditDto Audit { get; set; } = new();
}

public abstract class HouseholdWriteModel
{
    [Required, StringLength(150, MinimumLength = 2)]
    public string Name { get; set; } = string.Empty;

    [StringLength(300)]
    public string? Address { get; set; }

    [RegularExpression(@"^\+?[0-9 ()\-]{10,14}$", ErrorMessage = "Phone must be 10-14 digits (spaces, dashes, brackets and a leading + are allowed).")]
    public string? Phone { get; set; }
}

public class CreateHouseholdRequest : HouseholdWriteModel;

public class UpdateHouseholdRequest : HouseholdWriteModel
{
    [Required]
    public string RowVersion { get; set; } = string.Empty;
}

public class HouseholdListQuery : PagedQuery
{
    [StringLength(100)]
    public string? Search { get; set; }
}
