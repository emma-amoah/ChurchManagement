using System.ComponentModel.DataAnnotations;
using ChurchManagement.Api.Helpers;
using ChurchManagement.Api.Models;

namespace ChurchManagement.Api.Dtos;

public class UserDto
{
    public Guid Id { get; set; }
    public string FullName { get; set; } = string.Empty;
    public string Email { get; set; } = string.Empty;
    public bool IsActive { get; set; }
    public IReadOnlyList<string> Roles { get; set; } = [];
    public DateTime CreatedAt { get; set; }

    // Quick-unlock PIN: whether this user has one, and whether their role must set one
    public bool HasPin { get; set; }
    public bool MustSetPin { get; set; }
}

public class CreateUserRequest
{
    [Required, StringLength(150, MinimumLength = 2)]
    public string FullName { get; set; } = string.Empty;

    [Required, EmailAddress, StringLength(256)]
    public string Email { get; set; } = string.Empty;

    [Required, StringLength(100, MinimumLength = 10)]
    public string Password { get; set; } = string.Empty;

    [Required, AllowedValues(Roles.Admin, Roles.Pastor, Roles.Treasurer, Roles.Member)]
    public string Role { get; set; } = Roles.Member;
}

public class SetRoleRequest
{
    [Required, AllowedValues(Roles.Admin, Roles.Pastor, Roles.Treasurer, Roles.Member)]
    public string Role { get; set; } = string.Empty;
}

public class UserListQuery : PagedQuery
{
    [StringLength(100)]
    public string? Search { get; set; }

    [AllowedValues(null, Roles.Admin, Roles.Pastor, Roles.Treasurer, Roles.Member)]
    public string? Role { get; set; }
}
