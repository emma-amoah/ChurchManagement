namespace ChurchManagement.Api.Services.Sms;

public record SmsSendResult(bool Success, string? MessageId, string? Error)
{
    public static SmsSendResult Ok(string? messageId) => new(true, messageId, null);
    public static SmsSendResult Fail(string error) => new(false, null, error);
}

// Sends one text message under the given sender ID. Implementations must not throw for a failed send: return Fail instead.
public interface ISmsSender
{
    Task<SmsSendResult> SendAsync(string to, string content, string senderId, CancellationToken ct);
}
