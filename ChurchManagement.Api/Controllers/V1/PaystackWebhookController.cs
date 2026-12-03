using Asp.Versioning;
using ChurchManagement.Api.Services.Sms;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace ChurchManagement.Api.Controllers.V1;

// Paystack calls this when a payment succeeds. No sign-in: the call is trusted only if its signature matches our secret key.
[ApiController]
[ApiVersion("1.0")]
[Route("api/v{version:apiVersion}/paystack")]
[AllowAnonymous]
public class PaystackWebhookController(ISmsPurchaseService purchases) : ControllerBase
{
    [HttpPost("webhook")]
    [ProducesResponseType(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    public async Task<IActionResult> Webhook(CancellationToken ct)
    {
        // The signature covers the exact bytes Paystack sent, so the body is read as it is
        using var reader = new StreamReader(Request.Body);
        var body = await reader.ReadToEndAsync(ct);
        var signature = Request.Headers["x-paystack-signature"].FirstOrDefault();
        return await purchases.HandleWebhookAsync(body, signature, ct) ? Ok() : Unauthorized();
    }
}
