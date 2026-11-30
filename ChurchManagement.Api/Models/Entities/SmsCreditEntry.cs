namespace ChurchManagement.Api.Models.Entities;

// One line in a church's prepaid text-credit history. Credits are counted in message parts, like the monthly limit.
// Lines are only ever added, never edited. The church's current balance is Tenant.SmsCredits.
public class SmsCreditEntry : BaseEntity, ITenantOwned
{
    public Guid TenantId { get; set; }

    public SmsCreditKind Kind { get; set; }

    // Plus for credit that came in (top-up, adjustment, refund), minus for credit used or taken away
    public int Amount { get; set; }

    // Stops the same thing being recorded twice: "spend:{broadcast}", "refund:{broadcast}", later a payment reference
    public string? Reference { get; set; }

    public string? Note { get; set; }
}
