using System.Net.Http.Json;
using System.Text.Json;
using ChurchManagement.Api.Helpers;
using Microsoft.Extensions.Options;

namespace ChurchManagement.Api.Services.Sms;

// BMS API v2.0, "Quick Bulk SMS":
//   POST {BaseUrl}/sms/quick?key={ApiKey}
//   JSON body: { "recipient": ["0241234567"], "sender": "...", "message": "...", "is_schedule": false }
// Success is HTTP 200 with { "status": "success", "code": "2000", "summary": { "_id": campaignId, "total_sent": 1, ... } }.
// Each message here is sent as its own one-recipient campaign, because every person gets their own text
// ({FirstName}) and a one-recipient campaign gives a clean sent/failed result per person.
public class BmsSmsSender(HttpClient http, IOptions<SmsOptions> options, ILogger<BmsSmsSender> logger) : ISmsSender
{
    public async Task<SmsSendResult> SendAsync(string to, string content, string senderId, CancellationToken ct)
    {
        var o = options.Value;
        if (!o.IsConfigured)
            return SmsSendResult.Fail("SMS is not configured.");

        // BMS wants the key in the query string. It is never logged: only the status code and exception type are.
        var url = $"{o.BaseUrl.TrimEnd('/')}/sms/quick?key={Uri.EscapeDataString(o.ApiKey!.Trim())}";

        try
        {
            using var request = new HttpRequestMessage(HttpMethod.Post, url)
            {
                Content = JsonContent.Create(new
                {
                    recipient = new[] { PhoneNumber.ToLocal(to, o.DefaultCountryCode) },
                    sender = string.IsNullOrWhiteSpace(senderId) ? o.SenderId!.Trim() : senderId.Trim(),
                    message = content,
                    is_schedule = false
                })
            };

            using var response = await http.SendAsync(request, ct);
            var body = await response.Content.ReadAsStringAsync(ct);
            var reply = Reply.Parse(body);

            if (!response.IsSuccessStatusCode)
            {
                logger.LogWarning("BMS rejected an SMS with status {Status}", (int)response.StatusCode);
                return SmsSendResult.Fail($"BMS returned {(int)response.StatusCode}: {reply.Message ?? Shorten(body)}");
            }

            if (!string.Equals(reply.Status, "success", StringComparison.OrdinalIgnoreCase))
                return SmsSendResult.Fail($"BMS did not accept the message: {reply.Message ?? Shorten(body)}");

            // A 200 can still mean nothing was sent (for example a number outside the supported countries)
            if (reply.TotalSent is { } sent && sent < 1)
            {
                if (reply.InternationalDropped > 0)
                    return SmsSendResult.Fail("Not sent: this number is outside the countries BMS sends to from the standard SMS endpoint.");
                if (reply.TotalRejected > 0)
                    return SmsSendResult.Fail("Rejected by BMS.");
                return SmsSendResult.Fail("BMS did not send the message.");
            }

            return SmsSendResult.Ok(reply.CampaignId); // lets delivery be checked later via /campaign/{id}
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
            throw; // the app is shutting down
        }
        catch (Exception ex)
        {
            // Type only: the exception text can contain the request URL, and the URL contains the API key
            logger.LogWarning("Sending an SMS through BMS failed: {ErrorType}", ex.GetType().Name);
            return SmsSendResult.Fail($"Could not reach BMS: {ex.GetType().Name}");
        }
    }

    private static string Shorten(string text)
    {
        var oneLine = text.ReplaceLineEndings(" ").Trim();
        return oneLine.Length <= 300 ? oneLine : oneLine[..300];
    }

    private sealed record Reply(string? Status, string? Message, string? CampaignId, int? TotalSent, int InternationalDropped, int TotalRejected)
    {
        public static Reply Parse(string body)
        {
            try
            {
                using var doc = JsonDocument.Parse(body);
                var root = doc.RootElement;
                if (root.ValueKind != JsonValueKind.Object) return new Reply(null, null, null, null, 0, 0);

                string? campaignId = null;
                int? totalSent = null;
                int dropped = 0, rejected = 0;
                if (root.TryGetProperty("summary", out var summary) && summary.ValueKind == JsonValueKind.Object)
                {
                    campaignId = Text(summary, "_id");
                    totalSent = Number(summary, "total_sent");
                    dropped = Number(summary, "international_dropped") ?? 0;
                    rejected = Number(summary, "total_rejected") ?? 0;
                }
                return new Reply(Text(root, "status"), Text(root, "message"), campaignId, totalSent, dropped, rejected);
            }
            catch (JsonException)
            {
                return new Reply(null, null, null, null, 0, 0);
            }
        }

        private static string? Text(JsonElement e, string name) =>
            e.TryGetProperty(name, out var v) && v.ValueKind is JsonValueKind.String or JsonValueKind.Number ? v.ToString() : null;

        private static int? Number(JsonElement e, string name)
        {
            if (!e.TryGetProperty(name, out var v)) return null;
            if (v.ValueKind == JsonValueKind.Number && v.TryGetInt32(out var n)) return n;
            return v.ValueKind == JsonValueKind.String && int.TryParse(v.GetString(), out var s) ? s : null;
        }
    }
}
