namespace ChurchManagement.Api.Models.Entities;

// Tithe, Offering, Building Fund... Seeded at startup; deactivated, never deleted
public class GivingType : BaseEntity, ITenantOwned
{
    public Guid TenantId { get; set; }

    public string Name { get; set; } = string.Empty;
    public string? Description { get; set; }
    public bool IsActive { get; set; } = true;
}

// One counted collection (e.g. "Sunday 19 Oct offering"). The counters declare a total; the batch
// can only be Closed when the records add up to exactly that total. Closed batches are frozen.
public class GivingBatch : BaseEntity, ITenantOwned
{
    public Guid TenantId { get; set; }

    public DateOnly Date { get; set; }
    public string? Description { get; set; }

    public Guid? GatheringId { get; set; }
    public Gathering? Gathering { get; set; }

    public decimal DeclaredTotal { get; set; }
    public GivingBatchStatus Status { get; set; } = GivingBatchStatus.Open;
    public DateTime? ClosedAt { get; set; }
    public Guid? ClosedBy { get; set; }

    // Counted is not the same as banked: set when the money has reached the church's bank account
    public DateOnly? BankedOn { get; set; }
    public string? BankedReference { get; set; }
    public DateTime? BankedAt { get; set; }
    public Guid? BankedBy { get; set; }

    public ICollection<GivingRecord> Records { get; set; } = [];
}

// A single gift. MemberId is empty for anonymous gifts (e.g. the plate offering)
public class GivingRecord : BaseEntity, ITenantOwned
{
    public Guid TenantId { get; set; }

    public Guid BatchId { get; set; }
    public GivingBatch Batch { get; set; } = null!;

    public Guid? MemberId { get; set; }
    public Member? Member { get; set; }

    public Guid GivingTypeId { get; set; }
    public GivingType GivingType { get; set; } = null!;

    public decimal Amount { get; set; }
    public PaymentMethod Method { get; set; }
    public string? Reference { get; set; }
    public DateOnly GivenOn { get; set; }
    public string? Notes { get; set; }

    // Money records are never physically deleted: voiding keeps the row and records why
    public string? VoidReason { get; set; }
}

// A member says "I sent this by mobile money". It is only a claim until a treasurer matches it against the
// wallet SMS or statement and confirms it; confirming creates the real GivingRecord.
public class GiftClaim : BaseEntity, ITenantOwned
{
    public Guid TenantId { get; set; }

    public Guid MemberId { get; set; }
    public Member Member { get; set; } = null!;

    public Guid GivingTypeId { get; set; }
    public GivingType GivingType { get; set; } = null!;

    public decimal Amount { get; set; }
    public DateOnly SentOn { get; set; }

    // The provider's transaction ID, upper-case without spaces. Unique per church.
    public string TransactionId { get; set; } = string.Empty;
    public string? Note { get; set; }

    // MTN, Telecel, AirtelTigo or Other: the network the member paid with
    public string? Network { get; set; }

    public GiftClaimStatus Status { get; set; } = GiftClaimStatus.Pending;
    public DateTime? ReviewedAt { get; set; }
    public Guid? ReviewedBy { get; set; }
    public string? RejectReason { get; set; }

    // Set when confirmed
    public Guid? GivingRecordId { get; set; }
    public GivingRecord? GivingRecord { get; set; }
}
