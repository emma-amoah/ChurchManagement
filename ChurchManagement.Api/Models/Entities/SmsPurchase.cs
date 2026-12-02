namespace ChurchManagement.Api.Models.Entities;

// One attempt by a church to buy a pack of text credit online. Created when the church starts to pay;
// becomes Paid (and the credit is added to the church) once Paystack confirms the money was received.
public class SmsPurchase : BaseEntity, ITenantOwned
{
    public Guid TenantId { get; set; }

    // Our own reference, sent to Paystack and used to match the payment back. Unique.
    public string Reference { get; set; } = string.Empty;

    public string PackId { get; set; } = string.Empty;

    // Text credits bought, and what they cost, both fixed when the purchase starts
    public int Credits { get; set; }
    public int AmountPesewas { get; set; }

    public SmsPurchaseStatus Status { get; set; } = SmsPurchaseStatus.Pending;
    public DateTime? PaidAt { get; set; }
}
