namespace ChurchManagement.Api.Models.Entities;

public enum BillingCycle { Monthly = 1, Yearly = 2 }

// What was set by hand. The status people actually see is worked out from this and the dates (SubscriptionRules.Effective).
// Unverified: signed up on its own and has not confirmed the administrator's email yet (nobody can sign in, no trial running)
public enum TenantStatus { Trial = 1, Active = 2, Suspended = 3, Cancelled = 4, Unverified = 5 }

public enum TenantPaymentMethod { MobileMoney = 1, BankTransfer = 2, Cash = 3, Card = 4, Other = 5 }

// A subscription plan: its price and what it includes. Edited by the platform administrator.
public class Plan : BaseEntity
{
    public string Code { get; set; } = string.Empty;      // "starter", "standard", "premium"
    public string Name { get; set; } = string.Empty;
    public string? Description { get; set; }
    public decimal MonthlyPrice { get; set; }
    public decimal YearlyPrice { get; set; }

    // A lower price for a church's first paid months (for example GH₵150 for 6 months, then MonthlyPrice). null = no intro price.
    public decimal? IntroPrice { get; set; }
    public int? IntroMonths { get; set; }

    public string Currency { get; set; } = "GHS";

    // What the plan includes. null = no limit.
    public int? MaxMembers { get; set; }
    public int? MaxUsers { get; set; }
    public bool AllowMessaging { get; set; } = true;
    public bool AllowCustomBranding { get; set; }

    // Whether the church can make its own roles on top of the built-in ones (Admin, Pastor, Treasurer, Secretary, Member)
    public bool AllowCustomRoles { get; set; }

    // Texting: every church can send from the platform's default sender ID. Churches on a plan with this switched on
    // can have their own sender ID (set by the platform administrator once the SMS provider has approved it).
    public bool AllowCustomSenderId { get; set; }
    public int? MonthlySmsLimit { get; set; }              // text messages per calendar month (a long message counts as several). null = no limit

    public bool IsActive { get; set; } = true;             // inactive plans cannot be chosen for new subscriptions
    public int SortOrder { get; set; }
}

// A church that uses Overseer, with its plan and billing. "Tenant" in code, "church" on screen.
// Today the data of the one church in this database is tied to the tenant marked IsDefault.
// When the data gets a TenantId, every tenant gets its own slice.
public class Tenant : BaseEntity
{
    public string Name { get; set; } = string.Empty;
    public string Code { get; set; } = string.Empty;       // the church code typed at sign-in, lower case
    public string? ContactName { get; set; }
    public string? ContactEmail { get; set; }
    public string? ContactPhone { get; set; }
    public string? Notes { get; set; }

    // Where the church is and when it was founded. Required at self sign-up; older churches fill them in later.
    public DateOnly? FoundedOn { get; set; }
    public string? Region { get; set; }
    public string? Town { get; set; }
    public string? Area { get; set; }

    // Told to us at self sign-up (empty for churches added before, or by the back office)
    public string? Structure { get; set; }             // "Independent" or "Branch"
    public string? ParentDenomination { get; set; }
    public string? ContactRole { get; set; }
    public DateTime? AuthorityConfirmedAt { get; set; }

    // The initials that start this church's membership numbers. Set once.
    public string? MemberIdPrefix { get; set; }

    public Guid PlanId { get; set; }
    public Plan Plan { get; set; } = null!;
    public BillingCycle BillingCycle { get; set; } = BillingCycle.Monthly;
    public TenantStatus Status { get; set; } = TenantStatus.Trial;
    public DateTime? TrialEndsAt { get; set; }
    public DateTime? CurrentPeriodEnd { get; set; }        // paid up to here; null = no expiry
    public string? SuspendedReason { get; set; }

    // The church's own sender ID for texts (11 characters at most). Used only when approved by the SMS provider
    // and the plan allows it; otherwise the platform's default sender is used. Set by the platform administrator.
    public string? SmsSenderId { get; set; }
    public bool SmsSenderApproved { get; set; }

    // Prepaid text credit (message parts) used once the plan's monthly texts are gone. Every change has a line in SmsCreditEntry.
    public int SmsCredits { get; set; }

    // How many trial-ending reminders have been emailed (0, 1 or 2), so each goes out once
    public int TrialRemindersSent { get; set; }

    public bool IsDefault { get; set; }

    public ICollection<TenantPayment> Payments { get; set; } = [];
}

// Money received for a tenant. Recorded by hand (mobile money, bank transfer...) for now.
public class TenantPayment : BaseEntity
{
    public Guid TenantId { get; set; }
    public Tenant Tenant { get; set; } = null!;

    public decimal Amount { get; set; }
    public string Currency { get; set; } = "GHS";
    public TenantPaymentMethod Method { get; set; }
    public string? Reference { get; set; }                 // transaction id or receipt number
    public DateTime PaidAt { get; set; }
    public BillingCycle BillingCycle { get; set; }
    public DateTime PeriodStart { get; set; }
    public DateTime PeriodEnd { get; set; }
    public string? Note { get; set; }
}
