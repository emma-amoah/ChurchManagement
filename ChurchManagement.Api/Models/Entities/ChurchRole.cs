namespace ChurchManagement.Api.Models.Entities;

// A role a church has made (or one of the four it started with). Holds the list of things people in that role may do.
public class ChurchRole : BaseEntity, ITenantOwned
{
    public Guid TenantId { get; set; }

    public string Name { get; set; } = string.Empty;
    public string? Description { get; set; }

    // Set for Admin, Pastor, Treasurer and Member: they can be edited but not deleted or renamed
    public bool IsSystem { get; set; }

    // Comma-separated keys from Permissions.Catalogue
    public string Permissions { get; set; } = string.Empty;
}
