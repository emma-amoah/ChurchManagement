using System.ComponentModel.DataAnnotations;
using ChurchManagement.Api.Helpers;
using ChurchManagement.Api.Models;

namespace ChurchManagement.Api.Dtos;

public class MinistryDto
{
    public Guid Id { get; set; }
    public string Name { get; set; } = string.Empty;
    public string? Description { get; set; }
    public bool IsActive { get; set; }
    public MinistryKind Kind { get; set; }
    public DateOnly? EndsOn { get; set; }
    public int ActiveMemberCount { get; set; }
    public IReadOnlyList<MemberLookupDto> Leaders { get; set; } = [];
    public string RowVersion { get; set; } = string.Empty;
    public AuditDto Audit { get; set; } = new();
}

public abstract class MinistryWriteModel
{
    [Required, StringLength(100, MinimumLength = 2)]
    public string Name { get; set; } = string.Empty;

    [StringLength(500)]
    public string? Description { get; set; }

    public bool IsActive { get; set; } = true;

    [EnumDataType(typeof(MinistryKind))]
    public MinistryKind Kind { get; set; } = MinistryKind.Ministry;

    // Only meaningful for a special group
    public DateOnly? EndsOn { get; set; }
}

public class CreateMinistryRequest : MinistryWriteModel;

public class UpdateMinistryRequest : MinistryWriteModel
{
    [Required]
    public string RowVersion { get; set; } = string.Empty;
}

public class MinistryListQuery : PagedQuery
{
    [StringLength(100)]
    public string? Search { get; set; }
    public bool? IsActive { get; set; }
    public MinistryKind? Kind { get; set; }
}

public class MinistryMemberDto
{
    public Guid MemberId { get; set; }
    public string FullName { get; set; } = string.Empty;
    public string? Phone { get; set; }
    public MinistryRole Role { get; set; }
    public DateOnly JoinedOn { get; set; }
    public DateOnly? LeftOn { get; set; }
    public string RowVersion { get; set; } = string.Empty;
}

public class AddMinistryMemberRequest
{
    [Required]
    public Guid? MemberId { get; set; }

    [Required, EnumDataType(typeof(MinistryRole))]
    public MinistryRole? Role { get; set; }
}

public class ChangeMinistryRoleRequest
{
    [Required, EnumDataType(typeof(MinistryRole))]
    public MinistryRole? Role { get; set; }

    [Required]
    public string RowVersion { get; set; } = string.Empty;
}

public class MinistryRosterQuery : PagedQuery
{
    public bool IncludeFormer { get; set; }
}

public class MyMinistryDto
{
    public Guid MinistryId { get; set; }
    public string MinistryName { get; set; } = string.Empty;
    public MinistryKind Kind { get; set; }
    public MinistryRole Role { get; set; }
    public DateOnly JoinedOn { get; set; }
}
