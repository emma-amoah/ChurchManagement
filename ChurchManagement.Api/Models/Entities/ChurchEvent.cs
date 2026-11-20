namespace ChurchManagement.Api.Models.Entities;

// A dated entry on the church calendar (a conference, outreach, special announcement...).
// Different from a Gathering: nobody takes attendance for an event.
public class ChurchEvent : BaseEntity, ITenantOwned
{
    public Guid TenantId { get; set; }

    public string Title { get; set; } = string.Empty;
    public DateOnly Date { get; set; }
    public string? Description { get; set; }
}
