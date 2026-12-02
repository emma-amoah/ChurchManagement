using Asp.Versioning;
using ChurchManagement.Api.Dtos;
using ChurchManagement.Api.Helpers;
using ChurchManagement.Api.Models;
using ChurchManagement.Api.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace ChurchManagement.Api.Controllers.V1;

// Mobile money gifts: members say "I sent it", the treasurer confirms against the wallet SMS or statement.
[ApiController]
[ApiVersion("1.0")]
[Route("api/v{version:apiVersion}/giving")]
[Produces("application/json")]
public class GiftClaimsController(IGiftClaimService claims, IStatementImportService statements, ITreasurerDeskService desk, ICurrentUser currentUser) : ControllerBase
{
    private Guid UserId => currentUser.UserId ?? throw new UnauthorizedException("Not authenticated.");

    // What needs the treasurer's attention: pending gifts, batches to close, money counted but not banked.
    [HttpGet("desk")]
    [RequirePermission(Permissions.GivingManage)]
    [ProducesResponseType(typeof(TreasurerDeskDto), StatusCodes.Status200OK)]
    public async Task<ActionResult<TreasurerDeskDto>> Desk(CancellationToken ct) => Ok(await desk.GetAsync(ct));

    // Where to send the money. Any signed-in member can read it.
    [HttpGet("momo-account")]
    [ProducesResponseType(typeof(MomoAccountDto), StatusCodes.Status200OK)]
    public async Task<ActionResult<MomoAccountDto>> GetAccount(CancellationToken ct) =>
        Ok(await claims.GetMomoAccountAsync(UserId, ct));

    [HttpPut("momo-account")]
    [RequirePermission(Permissions.GivingManage)]
    [ProducesResponseType(typeof(MomoAccountDto), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    public async Task<ActionResult<MomoAccountDto>> UpdateAccount(UpdateMomoAccountRequest request, CancellationToken ct) =>
        Ok(await claims.UpdateMomoAccountAsync(request, ct));

    [HttpPost("claims")]
    [ProducesResponseType(typeof(GiftClaimDto), StatusCodes.Status201Created)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<IActionResult> Create(CreateGiftClaimRequest request, CancellationToken ct)
    {
        var created = await claims.CreateAsync(UserId, request, ct);
        return StatusCode(StatusCodes.Status201Created, created);
    }

    [HttpGet("claims/mine")]
    [ProducesResponseType(typeof(PagedResult<GiftClaimDto>), StatusCodes.Status200OK)]
    public async Task<ActionResult<PagedResult<GiftClaimDto>>> Mine([FromQuery] PagedQuery query, CancellationToken ct) =>
        Ok(await claims.MineAsync(UserId, query, ct));

    [HttpGet("claims")]
    [RequirePermission(Permissions.GivingManage)]
    [ProducesResponseType(typeof(PagedResult<GiftClaimDto>), StatusCodes.Status200OK)]
    public async Task<ActionResult<PagedResult<GiftClaimDto>>> List([FromQuery] GiftClaimListQuery query, CancellationToken ct) =>
        Ok(await claims.ListAsync(query, ct));

    public const int MaxStatementBytes = StatementImportService.MaxBytes;

    // Reads an MTN MoMo statement PDF and suggests which pending gifts it pays. Stores nothing.
    [HttpPost("claims/statement")]
    [RequirePermission(Permissions.GivingManage)]
    [RequestSizeLimit(MaxStatementBytes + 64 * 1024)]
    [ProducesResponseType(typeof(StatementPreviewDto), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    public async Task<ActionResult<StatementPreviewDto>> Statement(IFormFile file, CancellationToken ct)
    {
        await using var stream = file.OpenReadStream();
        return Ok(await statements.PreviewAsync(stream, ct));
    }

    [HttpPost("claims/{id:guid}/confirm")]
    [RequirePermission(Permissions.GivingManage)]
    [ProducesResponseType(typeof(GiftClaimDto), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<ActionResult<GiftClaimDto>> Confirm(Guid id, ConfirmGiftClaimRequest request, CancellationToken ct) =>
        Ok(await claims.ConfirmAsync(id, request, ct));

    [HttpPost("claims/{id:guid}/reject")]
    [RequirePermission(Permissions.GivingManage)]
    [ProducesResponseType(typeof(GiftClaimDto), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<ActionResult<GiftClaimDto>> Reject(Guid id, RejectGiftClaimRequest request, CancellationToken ct) =>
        Ok(await claims.RejectAsync(id, request, ct));
}
