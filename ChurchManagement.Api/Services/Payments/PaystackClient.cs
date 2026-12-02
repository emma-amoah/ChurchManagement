using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using ChurchManagement.Api.Helpers;
using Microsoft.Extensions.Options;

namespace ChurchManagement.Api.Services.Payments;

// What Paystack says about one payment
public record PaystackCharge(string Status, int AmountPesewas, string Currency, string Reference)
{
    public bool Succeeded => string.Equals(Status, "success", StringComparison.OrdinalIgnoreCase);
}

public interface IPaystackClient
{
    // Starts a payment and returns the page the person is sent to in order to pay
    Task<string> InitializeAsync(string email, int amountPesewas, string reference, string? callbackUrl, CancellationToken ct);

    // Asks Paystack what really happened to a payment. Null when Paystack does not know the reference.
    Task<PaystackCharge?> VerifyAsync(string reference, CancellationToken ct);
}

public class PaystackClient(HttpClient http, IOptions<PaystackOptions> options) : IPaystackClient
{
    private PaystackOptions Opt => options.Value;

    public async Task<string> InitializeAsync(string email, int amountPesewas, string reference, string? callbackUrl, CancellationToken ct)
    {
        using var request = Build(HttpMethod.Post, "/transaction/initialize");
        request.Content = JsonContent.Create(new
        {
            email,
            amount = amountPesewas,
            currency = "GHS",
            reference,
            callback_url = string.IsNullOrWhiteSpace(callbackUrl) ? null : callbackUrl
        });

        using var response = await http.SendAsync(request, ct);
        var body = await response.Content.ReadFromJsonAsync<InitializeReply>(ct);
        if (!response.IsSuccessStatusCode || body?.Data?.AuthorizationUrl is not { Length: > 0 } url)
            throw new HttpRequestException($"Paystack did not start the payment (HTTP {(int)response.StatusCode}): {body?.Message}");
        return url;
    }

    public async Task<PaystackCharge?> VerifyAsync(string reference, CancellationToken ct)
    {
        using var request = Build(HttpMethod.Get, $"/transaction/verify/{Uri.EscapeDataString(reference)}");
        using var response = await http.SendAsync(request, ct);
        if (response.StatusCode == System.Net.HttpStatusCode.NotFound) return null;
        var body = await response.Content.ReadFromJsonAsync<VerifyReply>(ct);
        if (!response.IsSuccessStatusCode)
            throw new HttpRequestException($"Paystack could not check the payment (HTTP {(int)response.StatusCode}): {body?.Message}");
        return body?.Data is { } d ? new PaystackCharge(d.Status ?? "", d.Amount, d.Currency ?? "", d.Reference ?? reference) : null;
    }

    private HttpRequestMessage Build(HttpMethod method, string path)
    {
        var request = new HttpRequestMessage(method, Opt.BaseUrl.TrimEnd('/') + path);
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", Opt.SecretKey);
        return request;
    }

    private class InitializeReply
    {
        [JsonPropertyName("message")] public string? Message { get; set; }
        [JsonPropertyName("data")] public InitializeData? Data { get; set; }
    }

    private class InitializeData
    {
        [JsonPropertyName("authorization_url")] public string? AuthorizationUrl { get; set; }
    }

    private class VerifyReply
    {
        [JsonPropertyName("message")] public string? Message { get; set; }
        [JsonPropertyName("data")] public VerifyData? Data { get; set; }
    }

    private class VerifyData
    {
        [JsonPropertyName("status")] public string? Status { get; set; }
        [JsonPropertyName("amount")] public int Amount { get; set; }
        [JsonPropertyName("currency")] public string? Currency { get; set; }
        [JsonPropertyName("reference")] public string? Reference { get; set; }
    }
}

// Paystack tells us about payments by calling our webhook. Every call carries x-paystack-signature:
// the HMAC-SHA512 of the exact request body, made with our secret key. Anything else is not from Paystack.
public static class PaystackWebhook
{
    public static string Sign(string body, string secretKey)
    {
        var hash = HMACSHA512.HashData(Encoding.UTF8.GetBytes(secretKey), Encoding.UTF8.GetBytes(body));
        return Convert.ToHexString(hash).ToLowerInvariant();
    }

    public static bool IsValid(string body, string? signature, string? secretKey)
    {
        if (string.IsNullOrWhiteSpace(secretKey) || string.IsNullOrWhiteSpace(signature)) return false;
        var expected = Encoding.ASCII.GetBytes(Sign(body, secretKey));
        var given = Encoding.ASCII.GetBytes(signature.Trim().ToLowerInvariant());
        return CryptographicOperations.FixedTimeEquals(expected, given);
    }

    // Reads a charge.success call. Null for any other kind of event or a body that cannot be read.
    public static PaystackCharge? ReadSuccessfulCharge(string body)
    {
        try
        {
            using var doc = JsonDocument.Parse(body);
            var root = doc.RootElement;
            if (root.GetProperty("event").GetString() != "charge.success") return null;
            var data = root.GetProperty("data");
            return new PaystackCharge(
                data.GetProperty("status").GetString() ?? "",
                data.GetProperty("amount").GetInt32(),
                data.GetProperty("currency").GetString() ?? "",
                data.GetProperty("reference").GetString() ?? "");
        }
        catch (Exception e) when (e is JsonException or KeyNotFoundException or InvalidOperationException or FormatException)
        {
            return null;
        }
    }
}
