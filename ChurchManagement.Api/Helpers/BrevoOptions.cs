namespace ChurchManagement.Api.Helpers;

// Brevo transactional email (https://developers.brevo.com). Keep ApiKey in .env, user-secrets or an
// environment variable, never in appsettings.json.
public class BrevoOptions
{
    public const string SectionName = "Brevo";

    public string BaseUrl { get; set; } = "https://api.brevo.com/v3";

    // Created in Brevo under SMTP & API > API Keys. Sent in the "api-key" header.
    public string? ApiKey { get; set; }

    // Must be a sender you added and verified in Brevo (Senders, domains & dedicated IPs > Senders)
    public string? SenderEmail { get; set; }
    public string SenderName { get; set; } = "Overseer";

    // Where replies go. Useful while the sender is a free address such as gmail.com
    public string? ReplyTo { get; set; }

    public bool IsConfigured =>
        !string.IsNullOrWhiteSpace(ApiKey) && !string.IsNullOrWhiteSpace(SenderEmail);
}
