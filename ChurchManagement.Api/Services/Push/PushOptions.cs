namespace ChurchManagement.Api.Services.Push;

// Settings section "Push". In Azure App Service these are the settings Push__PublicKey, Push__PrivateKey and Push__Subject.
// The private key is a secret: it lets whoever has it send alerts as this app. Never commit it.
public class PushOptions
{
    public const string SectionName = "Push";

    // VAPID public key (base64url). Safe to share: the browser needs it to subscribe.
    public string PublicKey { get; set; } = string.Empty;

    // VAPID private key (base64url)
    public string PrivateKey { get; set; } = string.Empty;

    // Who push services can contact about this sender, e.g. "mailto:you@example.com"
    public string Subject { get; set; } = string.Empty;

    public bool Enabled => !string.IsNullOrWhiteSpace(PublicKey) && !string.IsNullOrWhiteSpace(PrivateKey) && !string.IsNullOrWhiteSpace(Subject);
}
