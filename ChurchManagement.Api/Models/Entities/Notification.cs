namespace ChurchManagement.Api.Models.Entities;

// One line in a person's bell. It belongs to one sign-in account and is only ever shown to that account.
public class Notification : BaseEntity, ITenantOwned
{
    public Guid TenantId { get; set; }

    // The sign-in account it is for (ApplicationUser.Id). Not a foreign key: a notice must never block removing an account.
    public Guid UserId { get; set; }

    public NotificationType Type { get; set; } = NotificationType.General;
    public string Title { get; set; } = string.Empty;
    public string Body { get; set; } = string.Empty;

    // Where tapping it goes, as a path inside the web app (for example "/home"). Optional.
    public string? Link { get; set; }

    // null = unread
    public DateTime? ReadAt { get; set; }
}
