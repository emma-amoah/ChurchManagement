using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using ChurchManagement.Api.Helpers;
using Microsoft.Extensions.Options;

namespace ChurchManagement.Api.Services.Sms;

// Hubtel Programmable SMS: POST {BaseUrl} with HTTP Basic auth (ClientId:ClientSecret) and a JSON body of
// From, To, Content, RegisteredDelivery. One recipient per request.
public class HubtelSmsSender(HttpClient http, IOptions<SmsOptions> options, ILogger<HubtelSmsSender> logger) : ISmsSender
{
    public async Task<SmsSendResult> SendAsync(string to, string content, CancellationToken ct)
    {
        var o = options.Value;
        if (!o.IsConfigured)
            return SmsSendResult.Fail("SMS is not configured.");

        try
        {
            using var request = new HttpRequestMessage(HttpMethod.Post, o.BaseUrl);
            var credentials = Convert.ToBase64String(Encoding.UTF8.GetBytes($"{o.ClientId}:{o.ClientSecret}"));
            request.Headers.Authorization = new AuthenticationHeaderValue("Basic", credentials);
            request.Content = JsonContent.Create(new
            {
                From = o.SenderId!.Trim(),
                To = to,
                Content = content,
                RegisteredDelivery = true
            });

            using var response = await http.SendAsync(request, ct);
            var body = await response.Content.ReadAsStringAsync(ct);

            if (!response.IsSuccessStatusCode)
            {
                // Log the status only: the body can echo phone numbers and message text.
                logger.LogWarning("Hubtel rejected an SMS with status {Status}", (int)response.StatusCode);
                return SmsSendResult.Fail($"Hubtel returned {(int)response.StatusCode}: {Shorten(body)}");
            }

            return SmsSendResult.Ok(ReadMessageId(body));
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
            throw; // the app is shutting down
        }
        catch (Exception ex)
        {
            logger.LogWarning(ex, "Sending an SMS through Hubtel failed");
            return SmsSendResult.Fail($"Could not reach Hubtel: {ex.GetType().Name}");
        }
    }

    private static string? ReadMessageId(string body)
    {
        try
        {
            using var doc = JsonDocument.Parse(body);
            foreach (var name in new[] { "MessageId", "messageId" })
                if (doc.RootElement.ValueKind == JsonValueKind.Object && doc.RootElement.TryGetProperty(name, out var id))
                    return id.ToString();
        }
        catch (JsonException)
        {
            // the send worked; we just have no id to store
        }
        return null;
    }

    private static string Shorten(string text)
    {
        var oneLine = text.ReplaceLineEndings(" ").Trim();
        return oneLine.Length <= 300 ? oneLine : oneLine[..300];
    }
}
