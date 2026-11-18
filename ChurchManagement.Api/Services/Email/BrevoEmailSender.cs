using System.Net.Http.Json;
using System.Text.Json;
using ChurchManagement.Api.Helpers;
using Microsoft.Extensions.Options;

namespace ChurchManagement.Api.Services.Email;

// Brevo transactional API:
//   POST {BaseUrl}/smtp/email        header: api-key
//   JSON: { sender:{name,email}, to:[{email}], subject, htmlContent, textContent, replyTo:{email} }
// Success is HTTP 201 with { "messageId": "..." }. Errors carry { "code": "...", "message": "..." }.
// The API key, the message body (it holds reset links) and the recipient are never logged.
public class BrevoEmailSender(HttpClient http, IOptions<BrevoOptions> options, ILogger<BrevoEmailSender> logger) : IEmailSender
{
    public async Task SendAsync(string to, string subject, string body, CancellationToken ct)
    {
        var o = options.Value;
        if (!o.IsConfigured)
            throw new InvalidOperationException("Brevo is not configured. Set Brevo__ApiKey and Brevo__SenderEmail.");

        using var request = new HttpRequestMessage(HttpMethod.Post, $"{o.BaseUrl.TrimEnd('/')}/smtp/email");
        request.Headers.Add("api-key", o.ApiKey!.Trim());
        request.Headers.Add("accept", "application/json");
        request.Content = JsonContent.Create(new
        {
            sender = new { name = o.SenderName, email = o.SenderEmail!.Trim() },
            to = new[] { new { email = to } },
            subject,
            textContent = body,
            htmlContent = EmailTemplate.ToHtml(o.SenderName, body),
            replyTo = string.IsNullOrWhiteSpace(o.ReplyTo) ? null : new { email = o.ReplyTo.Trim() }
        }, options: new JsonSerializerOptions { DefaultIgnoreCondition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull });

        using var response = await http.SendAsync(request, ct);
        if (response.IsSuccessStatusCode)
        {
            logger.LogInformation("Email accepted by Brevo (subject: {Subject})", subject);
            return;
        }

        var detail = await ReadErrorAsync(response, ct);
        logger.LogWarning("Brevo rejected an email with status {Status}: {Detail}", (int)response.StatusCode, detail);
        throw new InvalidOperationException($"Brevo returned {(int)response.StatusCode}: {detail}");
    }

    private static async Task<string> ReadErrorAsync(HttpResponseMessage response, CancellationToken ct)
    {
        var text = await response.Content.ReadAsStringAsync(ct);
        try
        {
            using var doc = JsonDocument.Parse(text);
            if (doc.RootElement.TryGetProperty("message", out var m) && m.GetString() is { Length: > 0 } message)
                return message;
        }
        catch (JsonException) { }
        return text.Length > 200 ? text[..200] : text;
    }
}
