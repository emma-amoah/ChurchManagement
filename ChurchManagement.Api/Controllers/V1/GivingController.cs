using Asp.Versioning;
using ChurchManagement.Api.Helpers;
using ChurchManagement.Api.Models;
using ChurchManagement.Api.Dtos;
using ChurchManagement.Api.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace ChurchManagement.Api.Controllers.V1;

// Giving is confidential: individual records and batches are for Admin and Treasurer only
// (a Pastor sees totals through the reports, not who gave what). Members see their own giving through "mine".
[ApiController]
[ApiVersion("1.0")]
[Route("api/v{version:apiVersion}/giving")]
[Produces("application/json")]
public class GivingController(IGivingService giving, ICurrentUser currentUser) : ControllerBase
{
    [HttpGet("types")]
    [RequirePermission(Permissions.MembersLookup, Permissions.GivingManage, Permissions.ReportsView)]
    [ProducesResponseType(typeof(PagedResult<GivingTypeDto>), StatusCodes.Status200OK)]
    public async Task<ActionResult<PagedResult<GivingTypeDto>>> ListTypes([FromQuery] GivingTypeListQuery query, CancellationToken ct) =>
        Ok(await giving.ListTypesAsync(query, ct));

    [HttpPost("types")]
    [RequirePermission(Permissions.GivingManage)]
    [ProducesResponseType(typeof(GivingTypeDto), StatusCodes.Status201Created)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<IActionResult> CreateType(CreateGivingTypeRequest request, CancellationToken ct)
    {
        var created = await giving.CreateTypeAsync(request, ct);
        return StatusCode(StatusCodes.Status201Created, created);
    }

    [HttpPut("types/{id:guid}")]
    [RequirePermission(Permissions.GivingManage)]
    [ProducesResponseType(typeof(GivingTypeDto), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<ActionResult<GivingTypeDto>> UpdateType(Guid id, UpdateGivingTypeRequest request, CancellationToken ct) =>
        Ok(await giving.UpdateTypeAsync(id, request, ct));

    [HttpDelete("types/{id:guid}")]
    [RequirePermission(Permissions.GivingManage)]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<IActionResult> DeleteType(Guid id, CancellationToken ct)
    {
        await giving.DeleteTypeAsync(id, ct);
        return NoContent();
    }

    [HttpGet("batches")]
    [RequirePermission(Permissions.GivingManage)]
    [ProducesResponseType(typeof(PagedResult<GivingBatchDto>), StatusCodes.Status200OK)]
    public async Task<ActionResult<PagedResult<GivingBatchDto>>> ListBatches([FromQuery] GivingBatchListQuery query, CancellationToken ct) =>
        Ok(await giving.ListBatchesAsync(query, ct));

    [HttpGet("batches/{id:guid}")]
    [RequirePermission(Permissions.GivingManage)]
    [ProducesResponseType(typeof(GivingBatchDto), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<GivingBatchDto>> GetBatch(Guid id, CancellationToken ct) =>
        Ok(await giving.GetBatchAsync(id, ct));

    [HttpPost("batches")]
    [RequirePermission(Permissions.GivingManage)]
    [ProducesResponseType(typeof(GivingBatchDto), StatusCodes.Status201Created)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    public async Task<IActionResult> CreateBatch(CreateGivingBatchRequest request, CancellationToken ct)
    {
        var created = await giving.CreateBatchAsync(request, ct);
        return CreatedAtAction(nameof(GetBatch), new { id = created.Id }, created);
    }

    [HttpPut("batches/{id:guid}")]
    [RequirePermission(Permissions.GivingManage)]
    [ProducesResponseType(typeof(GivingBatchDto), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<ActionResult<GivingBatchDto>> UpdateBatch(Guid id, UpdateGivingBatchRequest request, CancellationToken ct) =>
        Ok(await giving.UpdateBatchAsync(id, request, ct));

    // Freezes the batch. Fails with 409 unless the records add up to exactly the declared total
    [HttpPost("batches/{id:guid}/close")]
    [RequirePermission(Permissions.GivingManage)]
    [ProducesResponseType(typeof(GivingBatchDto), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<ActionResult<GivingBatchDto>> CloseBatch(Guid id, CloseGivingBatchRequest request, CancellationToken ct) =>
        Ok(await giving.CloseBatchAsync(id, request, ct));

    // Exceptional step: Admin only, with a reason that is logged
    [HttpPost("batches/{id:guid}/reopen")]
    [RequirePermission(Permissions.GivingReopen)]
    [ProducesResponseType(typeof(GivingBatchDto), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<ActionResult<GivingBatchDto>> ReopenBatch(Guid id, ReopenGivingBatchRequest request, CancellationToken ct) =>
        Ok(await giving.ReopenBatchAsync(id, request, ct));

    // Month-end: the counted money has reached the bank. Closed batches only
    [HttpPost("batches/{id:guid}/bank")]
    [RequirePermission(Permissions.GivingManage)]
    [ProducesResponseType(typeof(GivingBatchDto), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<ActionResult<GivingBatchDto>> BankBatch(Guid id, BankGivingBatchRequest request, CancellationToken ct) =>
        Ok(await giving.BankBatchAsync(id, request, ct));

    // Exceptional step: Admin only, with a reason that is logged
    [HttpPost("batches/{id:guid}/unbank")]
    [RequirePermission(Permissions.GivingReopen)]
    [ProducesResponseType(typeof(GivingBatchDto), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<ActionResult<GivingBatchDto>> UnbankBatch(Guid id, UnbankGivingBatchRequest request, CancellationToken ct) =>
        Ok(await giving.UnbankBatchAsync(id, request, ct));

    [HttpDelete("batches/{id:guid}")]
    [RequirePermission(Permissions.GivingManage)]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<IActionResult> DeleteBatch(Guid id, CancellationToken ct)
    {
        await giving.DeleteBatchAsync(id, ct);
        return NoContent();
    }

    [HttpGet("batches/{batchId:guid}/records")]
    [RequirePermission(Permissions.GivingManage)]
    [ProducesResponseType(typeof(PagedResult<GivingRecordDto>), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<PagedResult<GivingRecordDto>>> ListRecords(Guid batchId, [FromQuery] PagedQuery query, CancellationToken ct) =>
        Ok(await giving.ListRecordsAsync(batchId, query, ct));

    [HttpPost("batches/{batchId:guid}/records")]
    [RequirePermission(Permissions.GivingManage)]
    [ProducesResponseType(typeof(GivingRecordDto), StatusCodes.Status201Created)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<IActionResult> CreateRecord(Guid batchId, CreateGivingRecordRequest request, CancellationToken ct)
    {
        var created = await giving.CreateRecordAsync(batchId, request, ct);
        return StatusCode(StatusCodes.Status201Created, created);
    }

    [HttpPut("records/{id:guid}")]
    [RequirePermission(Permissions.GivingManage)]
    [ProducesResponseType(typeof(GivingRecordDto), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<ActionResult<GivingRecordDto>> UpdateRecord(Guid id, UpdateGivingRecordRequest request, CancellationToken ct) =>
        Ok(await giving.UpdateRecordAsync(id, request, ct));

    // Removes a record from the books (soft delete) and keeps the reason. Open batches only
    [HttpPost("records/{id:guid}/void")]
    [RequirePermission(Permissions.GivingManage)]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<IActionResult> VoidRecord(Guid id, VoidGivingRecordRequest request, CancellationToken ct)
    {
        await giving.VoidRecordAsync(id, request, ct);
        return NoContent();
    }

    // The logged-in member's own giving for a year (default: this year), with the year's total
    [HttpGet("mine")]
    [ProducesResponseType(typeof(MyGivingPage), StatusCodes.Status200OK)]
    public async Task<ActionResult<MyGivingPage>> Mine([FromQuery] MyGivingQuery query, CancellationToken ct) =>
        Ok(await giving.MineAsync(currentUser.UserId ?? throw new UnauthorizedException("Not authenticated."), query, ct));
}
