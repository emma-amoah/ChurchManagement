using System.ComponentModel.DataAnnotations;

namespace ChurchManagement.Api.Helpers;

public class JwtOptions
{
    public const string SectionName = "Jwt";

    [Required] public string Issuer { get; set; } = string.Empty;
    [Required] public string Audience { get; set; } = string.Empty;

    // Must come from user-secrets or an environment variable. Never committed
    [Required, MinLength(32, ErrorMessage = "Jwt:SigningKey must be at least 32 characters.")]
    public string SigningKey { get; set; } = string.Empty;

    [Range(1, 60)] public int AccessTokenMinutes { get; set; } = 15;
    [Range(1, 30)] public int RefreshTokenDays { get; set; } = 7;
}

public class EmailOptions
{
    public const string SectionName = "Email";

    // Dev email outbox: messages are written here as .txt files (relative to the content root)
    [Required] public string OutboxPath { get; set; } = "App_Data/outbox";

    // Base URL of the front end, used to build password-reset links
    [Required] public string FrontendBaseUrl { get; set; } = "http://localhost:3000";
}

public class SeedOptions
{
    public const string SectionName = "Seed";

    public string? AdminEmail { get; set; }
    public string? AdminPassword { get; set; }
    public string AdminFullName { get; set; } = "System Administrator";
}

public class StorageOptions
{
    public const string SectionName = "Storage";

    // Where uploaded files live (relative to the content root). Never inside wwwroot, so files are only served through authorized endpoints
    [Required] public string RootPath { get; set; } = "App_Data/uploads";

    [Range(10 * 1024, 10 * 1024 * 1024)]
    public int MaxPhotoBytes { get; set; } = 2 * 1024 * 1024;
}
