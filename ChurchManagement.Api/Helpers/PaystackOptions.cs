namespace ChurchManagement.Api.Helpers;

// Paystack (online payment), config section "Paystack". Keep SecretKey in an environment variable (Paystack__SecretKey), never in appsettings.
// Use the test key (sk_test_...) until the Paystack account is live. With no key, online top-up is simply switched off.
public class PaystackOptions
{
    public const string SectionName = "Paystack";

    public string? SecretKey { get; set; }
    public string BaseUrl { get; set; } = "https://api.paystack.co";

    // Where Paystack sends the person after paying (the web app's Messages page). Paystack adds ?reference=... to it.
    public string? CallbackUrl { get; set; }

    public bool Enabled => !string.IsNullOrWhiteSpace(SecretKey);
}
