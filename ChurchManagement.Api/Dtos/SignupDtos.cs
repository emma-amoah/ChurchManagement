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

    [StringLength(30)]
    public string? Phone { get; set; }

    [Required, StringLength(100, MinimumLength = 10)]
    public string Password { get; set; } = string.Empty;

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
