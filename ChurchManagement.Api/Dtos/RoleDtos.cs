using System.ComponentModel.DataAnnotations;

namespace ChurchManagement.Api.Dtos;

public class PermissionDto
{
    public string Key { get; set; } = string.Empty;
    public string Group { get; set; } = string.Empty;
    public string Label { get; set; } = string.Empty;
    public string Description { get; set; } = string.Empty;
}

public class RoleDto
{
    public Guid Id { get; set; }
    public string Name { get; set; } = string.Empty;
    public string? Description { get; set; }

    // Admin, Pastor, Treasurer and Member: their abilities can be changed but they cannot be renamed or deleted
    public bool IsSystem { get; set; }
    public IReadOnlyList<string> Permissions { get; set; } = [];

    // How many sign-in accounts have this role
    public int UserCount { get; set; }
}

public class SaveRoleRequest
{
    [Required, StringLength(60, MinimumLength = 2)]
    public string Name { get; set; } = string.Empty;

    [StringLength(200)]
    public string? Description { get; set; }

    [Required]
    public List<string> Permissions { get; set; } = [];
}
