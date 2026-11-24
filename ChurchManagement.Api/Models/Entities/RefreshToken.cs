using System.ComponentModel.DataAnnotations;

namespace ChurchManagement.Api.Models.Entities;

// Only the SHA-256 hash of the token is stored. The raw token is shown to the client once.
public class RefreshToken
{
    public Guid Id { get; set; } = Guid.CreateVersion7();
    public Guid UserId { get; set; }
    public ApplicationUser User { get; set; } = null!;

    public string TokenHash { get; set; } = string.Empty;
    public DateTime CreatedAt { get; set; }
    public DateTime ExpiresAt { get; set; }
    public DateTime? RevokedAt { get; set; }
    public string? ReplacedByTokenHash { get; set; }
    public string? CreatedByIp { get; set; }

    // Quick-unlock PIN: set when the device locks itself, cleared by a successful unlock (a new token is issued)
    public bool RequiresPin { get; set; }
    public int PinAttempts { get; set; }

    // Two concurrent refreshes of the same token: the second one gets a 409
    [Timestamp]
    public byte[] RowVersion { get; set; } = [];

    public bool IsActive(DateTime nowUtc) => RevokedAt is null && ExpiresAt > nowUtc;
}
