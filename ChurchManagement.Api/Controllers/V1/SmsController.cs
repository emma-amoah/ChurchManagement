using Asp.Versioning;
using ChurchManagement.Api.Dtos;
using ChurchManagement.Api.Helpers;
using ChurchManagement.Api.Models;
using ChurchManagement.Api.Services.Sms;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace ChurchManagement.Api.Controllers.V1;

// Text messages to members (service reminders, visitor follow-ups...). Administrators only.
[ApiController]
[ApiVersion("1.0")]
[Route("api/v{version:apiVersion}/sms")]
[Produces("application/json")]
[RequirePermission(Permissions.SmsSend)]
public class SmsController(ISmsService sms, ISmsWalletService wallet, ISmsPurchaseService purchases) : ControllerBase
{
    // Prepaid text credit left and what happened to it lately
    [HttpGet("credit")]
    [ProducesResponseType(typeof(SmsWalletDto), StatusCodes.Status200OK)]
    public async Task<ActionResult<SmsWalletDto>> Credit(CancellationToken ct) => Ok(await wallet.GetAsync(ct));

    // The credit packs on sale and whether buying online is switched on
    [HttpGet("packs")]
    [ProducesResponseType(typeof(SmsPacksDto), StatusCodes.Status200OK)]
    public ActionResult<SmsPacksDto> Packs() => Ok(purchases.GetPacks());

    // Starts paying for a pack; send the person to the returned payment page
    [HttpPost("purchases")]
    [ProducesResponseType(typeof(SmsPurchaseStartedDto), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    public async Task<ActionResult<SmsPurchaseStartedDto>> StartPurchase(StartSmsPurchaseRequest request, CancellationToken ct) =>
        Ok(await purchases.StartAsync(request.PackId, ct));

    // Called when the person comes back from the payment page: checks with Paystack and adds the credit if it was paid
    [HttpPost("purchases/{reference}/verify")]
    [ProducesResponseType(typeof(SmsPurchaseResultDto), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<SmsPurchaseResultDto>> VerifyPurchase(string reference, CancellationToken ct) =>
        Ok(await purchases.VerifyAsync(reference, ct));

    // Is texting set up? The front end shows a warning when it is not
    [HttpGet("status")]
    [ProducesResponseType(typeof(SmsStatusDto), StatusCodes.Status200OK)]
    public async Task<ActionResult<SmsStatusDto>> Status(CancellationToken ct) => Ok(await sms.GetStatusAsync(ct));

    // How many people a message would reach (and who is left out and why). Sends nothing.
    [HttpPost("preview")]
    [ProducesResponseType(typeof(SmsPreviewDto), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    public async Task<ActionResult<SmsPreviewDto>> Preview(SmsPreviewRequest request, CancellationToken ct) =>
        Ok(await sms.PreviewAsync(request, ct));

    // Queues the broadcast and returns straight away; a background worker sends the messages.
    // Poll GET /sms/broadcasts/{id} for progress.
    [HttpPost("broadcasts")]
    [ProducesResponseType(typeof(SmsBroadcastDto), StatusCodes.Status202Accepted)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<IActionResult> Create(CreateSmsBroadcastRequest request, CancellationToken ct)
    {
        var created = await sms.CreateAsync(request, ct);
        return AcceptedAtAction(nameof(Get), new { id = created.Id }, created);
    }

    [HttpGet("broadcasts")]
    [ProducesResponseType(typeof(PagedResult<SmsBroadcastDto>), StatusCodes.Status200OK)]
    public async Task<ActionResult<PagedResult<SmsBroadcastDto>>> List([FromQuery] PagedQuery query, CancellationToken ct) =>
        Ok(await sms.ListAsync(query, ct));

    [HttpGet("broadcasts/{id:guid}")]
    [ProducesResponseType(typeof(SmsBroadcastDto), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<SmsBroadcastDto>> Get(Guid id, CancellationToken ct) =>
        Ok(await sms.GetAsync(id, ct));

    [HttpGet("broadcasts/{id:guid}/recipients")]
    [ProducesResponseType(typeof(PagedResult<SmsRecipientDto>), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<PagedResult<SmsRecipientDto>>> Recipients(Guid id, [FromQuery] SmsRecipientListQuery query, CancellationToken ct) =>
        Ok(await sms.ListRecipientsAsync(id, query, ct));
}
