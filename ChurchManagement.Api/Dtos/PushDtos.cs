using System.ComponentModel.DataAnnotations;

namespace ChurchManagement.Api.Dtos;

public class PushConfigDto
{
    // false until the server has its keys: the web app then does not offer alerts
    public bool Enabled { get; set; }

    // The VAPID public key the browser needs to subscribe
    public string? PublicKey { get; set; }
}

public class PushSubscribeRequest
{
    [Required, StringLength(1000)]
    public string Endpoint { get; set; } = string.Empty;

    [Required, StringLength(200)]
    public string P256dh { get; set; } = string.Empty;

    [Required, StringLength(100)]
    public string Auth { get; set; } = string.Empty;
}

public class PushUnsubscribeRequest
{
    [Required, StringLength(1000)]
    public string Endpoint { get; set; } = string.Empty;
}
