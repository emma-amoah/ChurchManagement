using ChurchManagement.Api.Models;

namespace ChurchManagement.Api.Models.Entities;

// One text message campaign sent by an administrator (a reminder to everyone, a follow-up to visitors...)
public class SmsBroadcast : BaseEntity, ITenantOwned
{
    public Guid TenantId { get; set; }

    // What the admin typed, with placeholders such as {FirstName} still in it
    public string Message { get; set; } = string.Empty;

    // Plain-words description of who it went to, e.g. "All active members"
    public string AudienceLabel { get; set; } = string.Empty;

    public SmsBroadcastStatus Status { get; set; } = SmsBroadcastStatus.Queued;

    // The sender ID the texts of this broadcast go out under (the church's own, or the platform's default)
    public string SenderId { get; set; } = string.Empty;

    public ICollection<SmsRecipient> Recipients { get; set; } = [];
}

// One message to one phone number, and how it went
public class SmsRecipient : BaseEntity, ITenantOwned
{
    public Guid TenantId { get; set; }

    public Guid BroadcastId { get; set; }
    public SmsBroadcast Broadcast { get; set; } = null!;

    public Guid? MemberId { get; set; }
    public Member? Member { get; set; }

    // Name and number as they were when the broadcast was created
    public string RecipientName { get; set; } = string.Empty;
    public string Phone { get; set; } = string.Empty; // international digits, no plus: 233241234567

    // The message after placeholders were filled in
    public string Content { get; set; } = string.Empty;

    // How many text messages this one counts as (a long message is split into several). Used for the monthly limit.
    public int Segments { get; set; } = 1;

    public SmsRecipientStatus Status { get; set; } = SmsRecipientStatus.Pending;
    public string? ProviderMessageId { get; set; }
    public string? Error { get; set; }
    public DateTime? SentAt { get; set; }
}
