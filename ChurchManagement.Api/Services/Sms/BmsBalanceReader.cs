using System.Text.Json;
using ChurchManagement.Api.Helpers;
using Microsoft.Extensions.Options;

namespace ChurchManagement.Api.Services.Sms;

// What is left on the provider account. Balance is null when it could not be read, with the reason in Error.
public sealed record SmsBalance(decimal? Balance, decimal? Bonus, string? Error);

public interface ISmsBalanceReader
{
    Task<SmsBalance> GetAsync(CancellationToken ct);
}

// GET {BaseUrl}{BalancePath}?key={ApiKey}  ->  { "status": "success", "balance": 4000, "bonus": 70 }
// Never throws: the back office should still open when the provider is down. The key is never logged.
public class BmsBalanceReader(HttpClient http, IOptions<SmsOptions> options, ILogger<BmsBalanceReader> logger) : ISmsBalanceReader
{
    public async Task<SmsBalance> GetAsync(CancellationToken ct)
    {
        var o = options.Value;
        if (!o.Enabled || string.IsNullOrWhiteSpace(o.ApiKey))
            return new SmsBalance(null, null, "Text messaging is not set up.");

        var path = "/" + o.BalancePath.Trim().TrimStart('/');
        var url = $"{o.BaseUrl.TrimEnd('/')}{path}?key={Uri.EscapeDataString(o.ApiKey.Trim())}";

        try
        {
            using var response = await http.GetAsync(url, ct);
            var body = await response.Content.ReadAsStringAsync(ct);
            if (!response.IsSuccessStatusCode)
            {
                logger.LogWarning("The SMS provider answered the balance check with status {Status}", (int)response.StatusCode);
                return new SmsBalance(null, null, $"The provider answered {(int)response.StatusCode}.");
            }
            return Parse(body);
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception ex)
        {
            logger.LogWarning("Checking the SMS balance failed: {ErrorType}", ex.GetType().Name); // type only: the message can hold the URL with the key
            return new SmsBalance(null, null, "Could not reach the SMS provider.");
        }
    }

    public static SmsBalance Parse(string body)
    {
        try
        {
            using var doc = JsonDocument.Parse(body);
            var root = doc.RootElement;
            if (root.ValueKind != JsonValueKind.Object) return new SmsBalance(null, null, "Unexpected reply from the SMS provider.");

            var balance = Number(root, "balance");
            if (balance is null) return new SmsBalance(null, null, "The provider's reply had no balance.");
            return new SmsBalance(balance, Number(root, "bonus"), null);
        }
        catch (JsonException)
        {
            return new SmsBalance(null, null, "Unexpected reply from the SMS provider.");
        }
    }

    private static decimal? Number(JsonElement e, string name)
    {
        if (!e.TryGetProperty(name, out var v)) return null;
        if (v.ValueKind == JsonValueKind.Number && v.TryGetDecimal(out var n)) return n;
        return v.ValueKind == JsonValueKind.String &&
               decimal.TryParse(v.GetString(), System.Globalization.NumberStyles.Number, System.Globalization.CultureInfo.InvariantCulture, out var s)
            ? s
            : null;
    }
}
