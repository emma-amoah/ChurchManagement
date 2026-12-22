using ChurchManagement.Api.Models.Entities;
using System.ComponentModel.DataAnnotations;

namespace ChurchManagement.Api.Dtos;

public class SignUpRequest
{
    [Required, StringLength(150, MinimumLength = 2)]
    public string ChurchName { get; set; } = string.Empty;

    // Chosen by the church: 3 to 30 letters, digits or hyphens. Suggested from the name when left empty.
    [StringLength(30)]
    public string? ChurchCode { get; set; }

    [Required, StringLength(150, MinimumLength = 2)]
    public string FullName { get; set; } = string.Empty;

    [Required, EmailAddress, StringLength(256)]
    public string Email { get; set; } = string.Empty;

    [Required, StringLength(30)]
    public string Phone { get; set; } = string.Empty;

    // "Independent" (or headquarters) or "Branch" of a denomination
    [Required, StringLength(20)] public string Structure { get; set; } = string.Empty;
    [StringLength(120)] public string? ParentDenomination { get; set; }

    // The position of the person signing up
    [Required, StringLength(60)] public string Role { get; set; } = string.Empty;

    // Must be true: they are authorised to open the account for this church
    public bool ConfirmAuthority { get; set; }

    [Required, StringLength(100, MinimumLength = 10)]
    public string Password { get; set; } = string.Empty;

    [Required] public DateOnly? DateFounded { get; set; }
    [Required, StringLength(40)] public string Region { get; set; } = string.Empty;
    [Required, StringLength(80)] public string Town { get; set; } = string.Empty;
    [StringLength(120)] public string? Area { get; set; }

    // Initials for membership numbers, 2 to 4 letters. Taken from the church name when left empty.
    [StringLength(4)] public string? MemberIdPrefix { get; set; }

    // Must be true: agreement to the Terms of Service and Privacy Policy
    public bool AcceptTerms { get; set; }
}

public class SignUpResponse
{
    public string Email { get; set; } = string.Empty;
    public string ChurchCode { get; set; } = string.Empty;
    public int TrialDays { get; set; }
}

public class VerifyEmailRequest
{
    [Required, EmailAddress, StringLength(256)]
    public string Email { get; set; } = string.Empty;

    [Required, StringLength(2000)]
    public string Token { get; set; } = string.Empty;
}

public class ResendVerificationRequest
{
    [Required, EmailAddress, StringLength(256)]
    public string Email { get; set; } = string.Empty;
}

public class CodeAvailabilityDto
{
    public string Code { get; set; } = string.Empty;
    public bool Available { get; set; }

    // Why it cannot be used (null when it can)
    public string? Reason { get; set; }
}

// A plan as shown to someone deciding whether to sign up
public class PublicPlanDto
{
    public string Code { get; set; } = string.Empty;
    public string Name { get; set; } = string.Empty;
    public string? Description { get; set; }
    public decimal MonthlyPrice { get; set; }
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

    public static PublicPlanDto From(Plan p) => new()
    {
        Code = p.Code, Name = p.Name, Description = p.Description, MonthlyPrice = p.MonthlyPrice, IntroPrice = p.IntroPrice, IntroMonths = p.IntroMonths, Currency = p.Currency,
        MaxMembers = p.MaxMembers, MaxUsers = p.MaxUsers, AllowMessaging = p.AllowMessaging,
        AllowCustomBranding = p.AllowCustomBranding, AllowCustomRoles = p.AllowCustomRoles, AllowCustomSenderId = p.AllowCustomSenderId, MonthlySmsLimit = p.MonthlySmsLimit
    };
}
