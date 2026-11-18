namespace ChurchManagement.Api.Models.Entities;

// The church's own name and logo. One row today; when the API serves several churches this
// becomes one row per church (add TenantId then). Who changed it and when comes from BaseEntity.
public class ChurchProfile : BaseEntity
{
    public string? Name { get; set; }

    // Logo for light backgrounds, already resized by the web app. Stored as-is after a content check.
    public byte[]? Logo { get; set; }
    public string? LogoContentType { get; set; }

    // Optional version for dark backgrounds (the menu is always dark)
    public byte[]? DarkLogo { get; set; }
    public string? DarkLogoContentType { get; set; }

    // Changes whenever a logo changes so browsers fetch the new picture instead of a cached one
    public Guid LogoVersion { get; set; } = Guid.NewGuid();
}
