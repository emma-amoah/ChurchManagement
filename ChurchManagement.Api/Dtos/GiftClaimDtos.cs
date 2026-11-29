using System.ComponentModel.DataAnnotations;
using ChurchManagement.Api.Models;

namespace ChurchManagement.Api.Dtos;

// What the Give page shows
public class MomoAccountDto
{
    public string? Number { get; set; }
    public string? AccountName { get; set; }
    // Whether members are texted when their gift is confirmed or rejected
    public bool SmsOnReview { get; set; }
    // The short code the member writes in the payment note
    public string? MyReference { get; set; }
    // Active giving types the member can choose from (members cannot call the giving types endpoint)
    public List<GivingTypeOptionDto> Types { get; set; } = [];
}

public class GivingTypeOptionDto
{
    public Guid Id { get; set; }
    public string Name { get; set; } = string.Empty;
}

public class UpdateMomoAccountRequest
{
    // Local (024...) or international (233...) form; stored in international form
    [Required, StringLength(20, MinimumLength = 9)]
    public string Number { get; set; } = string.Empty;

    [StringLength(80)]
    public string? AccountName { get; set; }

    // Leave out to keep the current setting
    public bool? SmsOnReview { get; set; }
}

public class CreateGiftClaimRequest
{
    [Required]
    public Guid GivingTypeId { get; set; }

    [Range(0.01, 10_000_000)]
    public decimal Amount { get; set; }

    [Required, StringLength(40, MinimumLength = 6)]
    public string TransactionId { get; set; } = string.Empty;

    // Defaults to today
    public DateOnly? SentOn { get; set; }

    [StringLength(200)]
    public string? Note { get; set; }

    // MTN, Telecel, AirtelTigo or Other. Optional.
    [StringLength(12)]
    public string? Network { get; set; }
}

public class GiftClaimDto
{
    public Guid Id { get; set; }
    public Guid MemberId { get; set; }
    public string MemberName { get; set; } = string.Empty;
    public string? MemberPhone { get; set; }
    public Guid GivingTypeId { get; set; }
    public string GivingTypeName { get; set; } = string.Empty;
    public decimal Amount { get; set; }
    public DateOnly SentOn { get; set; }
    public string TransactionId { get; set; } = string.Empty;
    public string? Note { get; set; }
    public string? Network { get; set; }
    public GiftClaimStatus Status { get; set; }
    public string? RejectReason { get; set; }
    public DateTime CreatedAt { get; set; }
    public DateTime? ReviewedAt { get; set; }
    public string RowVersion { get; set; } = string.Empty;
}

public class GiftClaimListQuery : Helpers.PagedQuery
{
    // Default is the to-do list: pending claims
    public GiftClaimStatus? Status { get; set; } = GiftClaimStatus.Pending;
}

public class ConfirmGiftClaimRequest
{
    [Required]
    public string RowVersion { get; set; } = string.Empty;
}

public class RejectGiftClaimRequest
{
    [Required]
    public string RowVersion { get; set; } = string.Empty;

    [Required, StringLength(300, MinimumLength = 3)]
    public string Reason { get; set; } = string.Empty;
}

public class StatementLineDto
{
    public DateTime At { get; set; }
    public string FromNumber { get; set; } = string.Empty;
    public string FromName { get; set; } = string.Empty;
    public decimal Amount { get; set; }
    public string TransactionId { get; set; } = string.Empty;
    public string? Note { get; set; }
    // The sender is on another network: the sender's own number may only appear in the note
    public bool IsInteroperability { get; set; }
}

public class StatementMatchDto
{
    public GiftClaimDto Claim { get; set; } = new();
    public StatementLineDto Line { get; set; } = new();
    // "TransactionId", "Phone" or "Possible"
    public string Level { get; set; } = string.Empty;
    // Same transaction ID but a different amount: check before confirming
    public bool AmountDiffers { get; set; }
}

// Nothing here is stored. The statement is read, matched and forgotten.
public class StatementPreviewDto
{
    public string WalletNumber { get; set; } = string.Empty;
    public int RowCount { get; set; }
    public int IncomingCount { get; set; }
    // Payments whose transaction ID is already recorded. They are left out of the lists below.
    public int AlreadyRecordedCount { get; set; }
    public List<StatementMatchDto> Matches { get; set; } = [];
    // Pending gifts that no statement line pays for
    public List<GiftClaimDto> PendingWithoutPayment { get; set; } = [];
    // Money that came in but nobody reported
    public List<StatementLineDto> UnclaimedLines { get; set; } = [];
}
