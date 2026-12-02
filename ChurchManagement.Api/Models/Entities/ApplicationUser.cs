using Microsoft.AspNetCore.Identity;

namespace ChurchManagement.Api.Models.Entities;

public class ApplicationUser : IdentityUser<Guid>
{
    public string FullName { get; set; } = string.Empty;

    // The church this account belongs to. null only for the Overseer platform account (SuperAdmin).
    // Not filtered automatically (sign-in must find the account first), so services check it by hand.
    public Guid? TenantId { get; set; }

    // The church role that decides what this account may do (see ChurchRole). null only for the platform account.
    public Guid? ChurchRoleId { get; set; }

    // Deactivated users cannot log in and their refresh tokens are revoked
    public bool IsActive { get; set; } = true;

    public DateTime CreatedAt { get; set; }

    // Hash of the 4-digit quick-unlock PIN (made with the Identity password hasher). null = no PIN set.
    public string? PinHash { get; set; }

    public ICollection<RefreshToken> RefreshTokens { get; set; } = [];
}
