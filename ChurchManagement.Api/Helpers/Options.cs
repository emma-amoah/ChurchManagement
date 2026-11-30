using System.ComponentModel.DataAnnotations;

namespace ChurchManagement.Api.Helpers;

// Quick-unlock PIN settings (config section "Pin")
public class PinOptions
{
    public const string SectionName = "Pin";

    // Away longer than this (plus one access-token lifetime) and the next return needs the PIN
    [Range(5, 720)] public int IdleMinutes { get; set; } = 30;

    // Wrong PINs allowed on one session before it is signed out and the password is needed
    [Range(3, 10)] public int MaxAttempts { get; set; } = 5;
}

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

    // "File" writes emails to the outbox folder (development). "Brevo" sends them for real.
    public string Provider { get; set; } = "File";

    // Base URL of the front end, used to build password-reset links
    [Required] public string FrontendBaseUrl { get; set; } = "http://localhost:3000";
}

public class SeedOptions
{
    public const string SectionName = "Seed";

    public string? AdminEmail { get; set; }
    public string? AdminPassword { get; set; }
    public string AdminFullName { get; set; } = "System Administrator";
    public string? SuperAdminEmail { get; set; }
    public string? SuperAdminPassword { get; set; }
    public string SuperAdminFullName { get; set; } = "Overseer Platform Administrator";
}

public class StorageOptions
{
    public const string SectionName = "Storage";

    // Where uploaded files live (relative to the content root). Never inside wwwroot, so files are only served through authorized endpoints
    [Required] public string RootPath { get; set; } = "App_Data/uploads";

    [Range(10 * 1024, 10 * 1024 * 1024)]
    public int MaxPhotoBytes { get; set; } = 2 * 1024 * 1024;
}

// BMS API v2.0 (SMS). Keep ApiKey in user-secrets or an environment variable, never in appsettings.
    public class SmsOptions
    {
        public const string SectionName = "Sms";

        public bool Enabled { get; set; }
        public string BaseUrl { get; set; } = "https://api.mnotify.com/api";

        // Sent to BMS as the "key" query parameter
        public string? ApiKey { get; set; }

        // The registered Sender ID (11 characters at most)
        public string? SenderId { get; set; }

        // Used to turn local numbers (024...) into international ones (23324...)
        public string DefaultCountryCode { get; set; } = "233";

        public int MaxRecipientsPerBroadcast { get; set; } = 2000;

        // How many messages are sent to BMS at the same time
        public int MaxConcurrency { get; set; } = 5;

        // Where the provider reports the account's remaining SMS credit, relative to BaseUrl: GET {BaseUrl}{BalancePath}?key=...
        // Expected reply: { "status": "success", "balance": 4000, "bonus": 70 }
        public string BalancePath { get; set; } = "/balance/sms";

        // The back office warns when the remaining credit is at or below this
        public int LowBalanceWarning { get; set; } = 200;

        public bool IsConfigured =>
            Enabled
            && !string.IsNullOrWhiteSpace(ApiKey)
            && !string.IsNullOrWhiteSpace(SenderId)
            && SenderId.Trim().Length <= 11;
    }