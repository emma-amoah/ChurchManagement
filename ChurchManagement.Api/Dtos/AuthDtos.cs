using System.ComponentModel.DataAnnotations;

namespace ChurchManagement.Api.Dtos;

public class LoginRequest
{
    [Required, EmailAddress, StringLength(256)]
    public string Email { get; set; } = string.Empty;

    [Required, StringLength(100)]
    public string Password { get; set; } = string.Empty;

    // Optional church code. When given, the account must belong to that church.
    [StringLength(30)]
    public string? ChurchCode { get; set; }
}

public class RefreshRequest
{
    [Required, StringLength(200)]
    public string RefreshToken { get; set; } = string.Empty;
}

public class LogoutRequest
{
    [Required, StringLength(200)]
    public string RefreshToken { get; set; } = string.Empty;
}

public class ChangePasswordRequest
{
    [Required, StringLength(100)]
    public string CurrentPassword { get; set; } = string.Empty;

    [Required, StringLength(100, MinimumLength = 10)]
    public string NewPassword { get; set; } = string.Empty;
}

public class ForgotPasswordRequest
{
    [Required, EmailAddress, StringLength(256)]
    public string Email { get; set; } = string.Empty;
}

public class ResetPasswordRequest
{
    [Required, EmailAddress, StringLength(256)]
    public string Email { get; set; } = string.Empty;

    [Required, StringLength(2000)]
    public string Token { get; set; } = string.Empty;

    [Required, StringLength(100, MinimumLength = 10)]
    public string NewPassword { get; set; } = string.Empty;
}

public class LockRequest
{
    [Required, StringLength(200)]
    public string RefreshToken { get; set; } = string.Empty;
}

public class UnlockRequest
{
    [Required, StringLength(200)]
    public string RefreshToken { get; set; } = string.Empty;

    [Required, StringLength(4, MinimumLength = 4)]
    public string Pin { get; set; } = string.Empty;
}

public class SetPinRequest
{
    [Required, StringLength(4, MinimumLength = 4)]
    public string Pin { get; set; } = string.Empty;

    // Needed only when replacing an existing PIN
    [StringLength(100)]
    public string? Password { get; set; }
}

public class AuthResponse
{
    public string AccessToken { get; set; } = string.Empty;
    public DateTime AccessTokenExpiresAtUtc { get; set; }
    public string RefreshToken { get; set; } = string.Empty;
    public DateTime RefreshTokenExpiresAtUtc { get; set; }
    public UserDto User { get; set; } = null!;
}
