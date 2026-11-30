namespace ChurchManagement.Api.Models.Entities;

// One browser or installed app of one signed-in account that agreed to receive push alerts.
// The address (Endpoint) belongs to the device's push service (Google, Apple, Mozilla...); P256dh and Auth are
// the keys used to encrypt what is sent to it. Together they are enough to alert that device, so they are never returned by the API.
public class WebPushSubscription : BaseEntity, ITenantOwned
{
    public Guid TenantId { get; set; }

    // The sign-in account (ApplicationUser.Id). Not a foreign key, like notifications.
    public Guid UserId { get; set; }

    public string Endpoint { get; set; } = string.Empty;

    // SHA-256 of the endpoint, base64: the endpoint is too long to put an index on
    public string EndpointHash { get; set; } = string.Empty;

    public string P256dh { get; set; } = string.Empty;
    public string Auth { get; set; } = string.Empty;

    // For the owner's own reference ("Chrome on Android"); clipped
    public string? UserAgent { get; set; }
}
