namespace ChurchManagement.Api.Models.Entities;

// The church's own name and logo. One row per church. Who changed it and when comes from BaseEntity.
public class ChurchProfile : BaseEntity, ITenantOwned
{
    public Guid TenantId { get; set; }

    public string? Name { get; set; }

    // Where members send mobile money gifts. Shown on the Give page.
    public string? MomoNumber { get; set; }
    public string? MomoAccountName { get; set; }

    // Text the member when their mobile money gift is confirmed or rejected. Off until the church turns it on.
    public bool SmsOnGiftReview { get; set; }

    // Logo for light backgrounds, already resized by the web app. Stored as-is after a content check.
    public byte[]? Logo { get; set; }
    public string? LogoContentType { get; set; }

    // Optional version for dark backgrounds (the menu is always dark)
    public byte[]? DarkLogo { get; set; }
    public string? DarkLogoContentType { get; set; }

    // Changes whenever a logo changes so browsers fetch the new picture instead of a cached one
    public Guid LogoVersion { get; set; } = Guid.NewGuid();
}
