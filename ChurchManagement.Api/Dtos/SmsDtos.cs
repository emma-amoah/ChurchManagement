using System.ComponentModel.DataAnnotations;
using ChurchManagement.Api.Helpers;
using ChurchManagement.Api.Models;

namespace ChurchManagement.Api.Dtos;

public class SmsStatusDto
{
    // False until Sms:Enabled, the Hubtel credentials and the Sender ID are all set
    public bool Configured { get; set; }
    // The sender ID this church's texts go out under right now
    public string? SenderId { get; set; }
    public bool UsingDefaultSender { get; set; }
    public int MaxRecipientsPerBroadcast { get; set; }

    // Text messages this calendar month (a long message counts as several) and the plan's limit; null = no limit
    public int UsedThisMonth { get; set; }
    public int? MonthlyLimit { get; set; }
    public int? RemainingThisMonth { get; set; }

    // Prepaid credit (message parts) that covers texts beyond the plan's monthly limit
    public int WalletCredits { get; set; }

    // The credit level at or below which the church is warned
    public int LowCreditWarning { get; set; }
}

// A church's prepaid text credit and its latest history (newest first)
public class SmsWalletDto
{
    public int Credits { get; set; }
    public IReadOnlyList<SmsCreditEntryDto> Entries { get; set; } = [];
}

public class SmsCreditEntryDto
{
    public Guid Id { get; set; }
    public DateTime CreatedAt { get; set; }
    // TopUp, Adjustment, Spend or Refund
    public string Kind { get; set; } = string.Empty;
    // Plus = credit added, minus = credit used
    public int Amount { get; set; }
    public string? Note { get; set; }
}

public class SmsAudienceRequest : IValidatableObject
{
    [Required, EnumDataType(typeof(SmsAudienceKind))]
    public SmsAudienceKind? Kind { get; set; }

    // Kind = Ministry
    public Guid? MinistryId { get; set; }

    // Kind = SelectedMembers
    [MaxLength(500)]
    public List<Guid>? MemberIds { get; set; }

    // Kind = FirstTimeVisitors: only visitors added in the last N days (empty = every visitor)
    [Range(1, 365)]
    public int? AddedWithinDays { get; set; }

    public IEnumerable<ValidationResult> Validate(ValidationContext context)
    {
        if (Kind == SmsAudienceKind.Ministry && MinistryId is null)
            yield return new ValidationResult("Choose a ministry.", [nameof(MinistryId)]);
        if (Kind == SmsAudienceKind.SelectedMembers && (MemberIds is null || MemberIds.Count == 0))
            yield return new ValidationResult("Choose at least one member.", [nameof(MemberIds)]);
    }
}

public class SmsPreviewRequest
{
    [Required]
    public SmsAudienceRequest Audience { get; set; } = new();

    // Optional: when given, the preview also shows sample messages and the SMS length
    [StringLength(640)]
    public string? Message { get; set; }
}

public class CreateSmsBroadcastRequest
{
    // May contain {FirstName} and {FullName}
    [Required, StringLength(640, MinimumLength = 2)]
    public string Message { get; set; } = string.Empty;

    [Required]
    public SmsAudienceRequest Audience { get; set; } = new();
}

public class SmsSampleDto
{
    public string RecipientName { get; set; } = string.Empty;
    public string Phone { get; set; } = string.Empty;
    public string Content { get; set; } = string.Empty;
}

public class SmsPreviewDto
{
    public string AudienceLabel { get; set; } = string.Empty;

    // People who would receive a message
    public int EligibleCount { get; set; }

    // People left out, and why
    public int NoPhoneCount { get; set; }
    public int InvalidPhoneCount { get; set; }
    public int DuplicatePhoneCount { get; set; }

    // Length of the longest message once names are filled in, and how many SMS parts it costs per person
    public int Characters { get; set; }
    public int Segments { get; set; }

    public int MaxRecipients { get; set; }
    public List<SmsSampleDto> Samples { get; set; } = [];
}

public class SmsBroadcastDto
{
    public Guid Id { get; set; }
    public string Message { get; set; } = string.Empty;
    public string AudienceLabel { get; set; } = string.Empty;
    public SmsBroadcastStatus Status { get; set; }
    public int RecipientCount { get; set; }
    public int SentCount { get; set; }
    public int FailedCount { get; set; }
    public int PendingCount { get; set; }
    public DateTime CreatedAt { get; set; }
    public string? CreatedByName { get; set; }
}

public class SmsRecipientDto
{
    public Guid Id { get; set; }
    public Guid? MemberId { get; set; }
    public string RecipientName { get; set; } = string.Empty;
    public string Phone { get; set; } = string.Empty;
    public SmsRecipientStatus Status { get; set; }
    public string? Error { get; set; }
    public DateTime? SentAt { get; set; }
}

public class SmsRecipientListQuery : PagedQuery
{
    public SmsRecipientStatus? Status { get; set; }
}

public class SmsPackDto
{
    public string Id { get; set; } = string.Empty;
    public int Credits { get; set; }
    public decimal Price { get; set; }          // GH₵
    public decimal PricePerText { get; set; }   // GH₵, for showing the saving on bigger packs
}

public class SmsPacksDto
{
    // False until the Paystack key is set: the web hides the buy buttons
    public bool Enabled { get; set; }
    public IReadOnlyList<SmsPackDto> Packs { get; set; } = [];
}

public class StartSmsPurchaseRequest
{
    [System.ComponentModel.DataAnnotations.Required]
    public string PackId { get; set; } = string.Empty;
}

public class SmsPurchaseStartedDto
{
    public string Reference { get; set; } = string.Empty;
    // Send the person here to pay
    public string PaymentUrl { get; set; } = string.Empty;
}

public class SmsPurchaseResultDto
{
    public string Reference { get; set; } = string.Empty;
    // Pending, Paid or Failed
    public string Status { get; set; } = string.Empty;
    public int Credits { get; set; }
}
