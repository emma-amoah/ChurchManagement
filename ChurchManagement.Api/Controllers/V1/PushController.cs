using Asp.Versioning;
using ChurchManagement.Api.Dtos;
using ChurchManagement.Api.Services.Push;
using Microsoft.AspNetCore.Mvc;

namespace ChurchManagement.Api.Controllers.V1;

// Turning phone and browser alerts on or off, for the browser the signed-in person is using
[ApiController]
[ApiVersion("1.0")]
[Route("api/v{version:apiVersion}/push")]
[Produces("application/json")]
public class PushController(IPushSubscriptionService push) : ControllerBase
{
    // Whether alerts are available, and the public key the browser needs
    [HttpGet("config")]
    [ProducesResponseType(typeof(PushConfigDto), StatusCodes.Status200OK)]
    public ActionResult<PushConfigDto> Config() => Ok(push.GetConfig());

    [HttpPost("subscribe")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    public async Task<IActionResult> Subscribe(PushSubscribeRequest request, CancellationToken ct)
    {
        await push.SubscribeAsync(request, Request.Headers.UserAgent.ToString(), ct);
        return NoContent();
    }

    [HttpPost("unsubscribe")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    public async Task<IActionResult> Unsubscribe(PushUnsubscribeRequest request, CancellationToken ct)
    {
        await push.UnsubscribeAsync(request.Endpoint, ct);
        return NoContent();
    }
}
