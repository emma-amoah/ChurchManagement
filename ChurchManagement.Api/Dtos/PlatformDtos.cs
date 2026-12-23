using System.ComponentModel.DataAnnotations;
using ChurchManagement.Api.Helpers;
using ChurchManagement.Api.Models.Entities;

namespace ChurchManagement.Api.Dtos;

public class PlanDto
{
    public Guid Id { get; set; }
    public string Code { get; set; } = string.Empty;
    public string Name { get; set; } = string.Empty;
    public string? Description { get; set; }
    public decimal MonthlyPrice { get; set; }
    public decimal YearlyPrice { get; set; }
    public decimal? IntroPrice { get; set; }
    public int? IntroMonths { get; set; }
    public string Currency { get; set; } = "GHS";
    public int? MaxMembers { get; set; }
    public int? MaxUsers { get; set; }
    public bool AllowMessaging { get; set; }
    public bool AllowCustomBranding { get; set; }
    public bool AllowCustomRoles { get; set; }
    public bool AllowCustomSenderId { get; set; }
    public int? MonthlySmsLimit { get; set; }
    public bool IsActive { get; set; }
    public int SortOrder { get; set; }
    public int ChurchCount { get; set; }
}

public class PlanRequest
{
    // Only used when creating. A plan's code never changes.
    [RegularExpression("^[a-z0-9][a-z0-9-]{1,28}$", ErrorMessage = "Use 2 to 29 lower-case letters, numbers or hyphens.")]
    public string? Code { get; set; }

    [Required, StringLength(60, MinimumLength = 2)]
    public string Name { get; set; } = string.Empty;

    [StringLength(300)]
    public string? Description { get; set; }

    [Range(0, 10_000_000)] public decimal MonthlyPrice { get; set; }
    [Range(0, 100_000_000)] public decimal YearlyPrice { get; set; }
    [Range(0, 10_000_000)] public decimal? IntroPrice { get; set; }
    [Range(1, 60)] public int? IntroMonths { get; set; }

    [Range(1, 1_000_000)] public int? MaxMembers { get; set; }
    [Range(1, 100_000)] public int? MaxUsers { get; set; }
    public bool AllowMessaging { get; set; } = true;
    public bool AllowCustomBranding { get; set; }
    public bool AllowCustomRoles { get; set; }
    public bool AllowCustomSenderId { get; set; }
    [Range(1, 10_000_000)] public int? MonthlySmsLimit { get; set; }
    public bool IsActive { get; set; } = true;
    [Range(0, 1000)] public int SortOrder { get; set; }
}

public class TenantListQuery : PagedQuery
{
    [StringLength(100)]
    public string? Search { get; set; }

    // Trial, Active, PastDue, Expired, Suspended or Cancelled (the status as people see it)
    [AllowedValues(null, "Trial", "Active", "PastDue", "Expired", "Suspended", "Cancelled")]
    public string? Status { get; set; }
}

public class TenantListItemDto
{
    public Guid Id { get; set; }
    public string Name { get; set; } = string.Empty;
    public string Code { get; set; } = string.Empty;
    public string PlanCode { get; set; } = string.Empty;
    public string PlanName { get; set; } = string.Empty;
    public string BillingCycle { get; set; } = string.Empty;
    public string Status { get; set; } = string.Empty;           // as set by hand
    public string EffectiveStatus { get; set; } = string.Empty;  // as it applies today
    public DateTime? CurrentPeriodEnd { get; set; }
    public DateTime? TrialEndsAt { get; set; }
    public string? ContactName { get; set; }
    public string? ContactEmail { get; set; }
    public bool IsDefault { get; set; }
    public DateTime CreatedAt { get; set; }   // when the church joined Overseer
    public DateOnly? FoundedOn { get; set; }
    public string? Region { get; set; }
    public string? Town { get; set; }
}

public class TenantDto : TenantListItemDto
{
    public Guid PlanId { get; set; }
    public string? Area { get; set; }
    public string? MemberIdPrefix { get; set; }
    public string? Structure { get; set; }
    public string? ParentDenomination { get; set; }
    public string? ContactRole { get; set; }
    public DateTime? AuthorityConfirmedAt { get; set; }
    public string? ContactPhone { get; set; }
    public string? Notes { get; set; }
    public string? SuspendedReason { get; set; }

    // Texting: the church's own sender ID, whether the provider approved it, what the plan allows, and use this month
    public string? SmsSenderId { get; set; }
    public bool SmsSenderApproved { get; set; }
    public bool PlanAllowsCustomSenderId { get; set; }
    public int? PlanMonthlySmsLimit { get; set; }
    public int SmsUsedThisMonth { get; set; }
    // Prepaid text credit the church has left
    public int SmsCredits { get; set; }
    // What the next monthly payment should be, and how the intro price is going (PaidMonths counts monthly payments so far)
    public decimal NextMonthlyPrice { get; set; }
    public int PaidMonths { get; set; }
    public int IntroMonthsLeft { get; set; }
    public IReadOnlyList<PaymentDto> Payments { get; set; } = [];
}

public class PaymentDto
{
    public Guid Id { get; set; }
    public decimal Amount { get; set; }
    public string Currency { get; set; } = "GHS";
    public string Method { get; set; } = string.Empty;
    public string? Reference { get; set; }
    public DateTime PaidAt { get; set; }
    public string BillingCycle { get; set; } = string.Empty;
    public DateTime PeriodStart { get; set; }
    public DateTime PeriodEnd { get; set; }
    public string? Note { get; set; }
}

public class CreateTenantRequest
{
    [Required, StringLength(120, MinimumLength = 2)]
    public string Name { get; set; } = string.Empty;

    // What the church types at sign-in
    [Required, RegularExpression("^[a-z0-9][a-z0-9-]{2,29}$", ErrorMessage = "Use 3 to 30 lower-case letters, numbers or hyphens.")]
    public string Code { get; set; } = string.Empty;

    [StringLength(120)] public string? ContactName { get; set; }
    [EmailAddress, StringLength(256)] public string? ContactEmail { get; set; }
    [StringLength(30)] public string? ContactPhone { get; set; }
    [StringLength(1000)] public string? Notes { get; set; }

    public DateOnly? FoundedOn { get; set; }
    [StringLength(40)] public string? Region { get; set; }
    [StringLength(80)] public string? Town { get; set; }
    [StringLength(120)] public string? Area { get; set; }
    [StringLength(4)] public string? MemberIdPrefix { get; set; }

    [Required] public Guid PlanId { get; set; }
    [AllowedValues("Monthly", "Yearly")] public string BillingCycle { get; set; } = "Monthly";

    // 0 = start as an active, unpaid subscription; more than 0 = free trial of that many days
    [Range(0, 90)] public int TrialDays { get; set; } = 14;

    // Optional: the church's first administrator. They get an email with a link to choose a password.
    [EmailAddress, StringLength(256)] public string? AdminEmail { get; set; }
    [StringLength(150)] public string? AdminFullName { get; set; }
}

public class UpdateTenantRequest
{
    [Required, StringLength(120, MinimumLength = 2)]
    public string Name { get; set; } = string.Empty;

    [StringLength(120)] public string? ContactName { get; set; }
    [EmailAddress, StringLength(256)] public string? ContactEmail { get; set; }
    [StringLength(30)] public string? ContactPhone { get; set; }
    [StringLength(1000)] public string? Notes { get; set; }

    public DateOnly? FoundedOn { get; set; }
    [StringLength(40)] public string? Region { get; set; }
    [StringLength(80)] public string? Town { get; set; }
    [StringLength(120)] public string? Area { get; set; }
}

// A church's own view of where it is and when it was founded
public class ChurchDetailsDto
{
    public DateOnly? FoundedOn { get; set; }
    public string? Region { get; set; }
    public string? Town { get; set; }
    public string? Area { get; set; }
    public string? MemberIdPrefix { get; set; }
}

public class UpdateChurchDetailsRequest
{
    [Required] public DateOnly? FoundedOn { get; set; }
    [Required, StringLength(40)] public string Region { get; set; } = string.Empty;
    [Required, StringLength(80)] public string Town { get; set; } = string.Empty;
    [StringLength(120)] public string? Area { get; set; }
}

public class SetSmsSenderRequest
{
    // Letters and digits, at most 11 characters, at least one letter (what SMS providers accept). Empty = remove the church's own sender ID.
    [RegularExpression("^(?=.*[A-Za-z])[A-Za-z0-9]{3,11}$", ErrorMessage = "Use 3 to 11 letters and digits, with at least one letter. No spaces.")]
    public string? SenderId { get; set; }

    // True once the SMS provider has approved this sender ID. Until then the church's texts use the default sender.
    public bool Approved { get; set; }
}

public class ChangePlanRequest
{
    [Required] public Guid PlanId { get; set; }
    [AllowedValues("Monthly", "Yearly")] public string BillingCycle { get; set; } = "Monthly";
}

public class RecordPaymentRequest
{
    [Range(0.01, 100_000_000)] public decimal Amount { get; set; }

    [AllowedValues("MobileMoney", "BankTransfer", "Cash", "Card", "Other")]
    public string Method { get; set; } = "MobileMoney";

    [StringLength(100)] public string? Reference { get; set; }

    // Defaults to now
    public DateTime? PaidAt { get; set; }

    // How many months (or years, on a yearly plan) this payment covers
    [Range(1, 24)] public int Periods { get; set; } = 1;

    [StringLength(300)] public string? Note { get; set; }
}

public class ReasonRequest
{
    [Required, StringLength(300, MinimumLength = 5)]
    public string Reason { get; set; } = string.Empty;
}

public class PlatformSummaryDto
{
    public int TotalChurches { get; set; }
    public Dictionary<string, int> ByStatus { get; set; } = [];
    public decimal MonthlyRecurring { get; set; }
    public string Currency { get; set; } = "GHS";
    public IReadOnlyList<TenantListItemDto> EndingSoon { get; set; } = [];
    public IReadOnlyList<RecentPaymentDto> RecentPayments { get; set; } = [];
}

public class RecentPaymentDto
{
    public string ChurchName { get; set; } = string.Empty;
    public decimal Amount { get; set; }
    public string Currency { get; set; } = "GHS";
    public DateTime PaidAt { get; set; }
}

// What the signed-in church is allowed to do. Returned to the web app so it can explain limits before they are hit.
public class EntitlementsDto
{
    public string PlanCode { get; set; } = "unlimited";
    public string PlanName { get; set; } = "Overseer";
    public string ChurchName { get; set; } = string.Empty;
    public string Status { get; set; } = "Active";
    public DateTime? CurrentPeriodEnd { get; set; }
    public DateTime? TrialEndsAt { get; set; }
    public DateTime? GraceEndsAt { get; set; }
    public bool ReadOnly { get; set; }
    public bool AllowMessaging { get; set; } = true;
    public bool AllowCustomBranding { get; set; } = true;
    public bool AllowCustomRoles { get; set; } = true;
    public int? MaxMembers { get; set; }
    public int? MaxUsers { get; set; }
    public int? MemberCount { get; set; }
    public int? UserCount { get; set; }
}

public class AdjustSmsCreditRequest
{
    // Plus adds credit, minus takes it away (message parts)
    [Range(-1_000_000, 1_000_000)]
    public int Amount { get; set; }

    [MaxLength(200)]
    public string? Note { get; set; }
}
