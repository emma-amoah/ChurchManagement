namespace ChurchManagement.Api.Models.Entities;

// A notice from the church leadership that every member sees on their Home page until it expires.
public class Announcement : BaseEntity, ITenantOwned
{
    public Guid TenantId { get; set; }

    public string Title { get; set; } = string.Empty;
    public string Body { get; set; } = string.Empty;

    // Pinned notices are listed first
    public bool IsPinned { get; set; }

    // Last day it is shown. Null = until someone removes it.
    public DateOnly? ExpiresOn { get; set; }
}
