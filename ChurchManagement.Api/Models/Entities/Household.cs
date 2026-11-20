namespace ChurchManagement.Api.Models.Entities;

public class Household : BaseEntity, ITenantOwned
{
    public Guid TenantId { get; set; }

    public string Name { get; set; } = string.Empty;
    public string? Address { get; set; }
    public string? Phone { get; set; }

    public ICollection<Member> Members { get; set; } = [];
}
