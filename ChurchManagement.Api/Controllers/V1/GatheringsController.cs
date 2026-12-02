using Asp.Versioning;
using ChurchManagement.Api.Helpers;
using ChurchManagement.Api.Models;
using ChurchManagement.Api.Dtos;
using ChurchManagement.Api.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace ChurchManagement.Api.Controllers.V1;

// Services and meetings, and who attended them. Staff only, except "mine"
[ApiController]
[ApiVersion("1.0")]
[Route("api/v{version:apiVersion}/gatherings")]
[Produces("application/json")]
public class GatheringsController(IGatheringService gatherings, ICurrentUser currentUser) : ControllerBase
{
    [HttpGet]
    [RequirePermission(Permissions.AttendanceManage)]
    [ProducesResponseType(typeof(PagedResult<GatheringDto>), StatusCodes.Status200OK)]
    public async Task<ActionResult<PagedResult<GatheringDto>>> List([FromQuery] GatheringListQuery query, CancellationToken ct) =>
        Ok(await gatherings.ListAsync(query, ct));

    // The gatherings the logged-in member attended
    [HttpGet("mine")]
    [ProducesResponseType(typeof(PagedResult<MyAttendanceDto>), StatusCodes.Status200OK)]
    public async Task<ActionResult<PagedResult<MyAttendanceDto>>> Mine([FromQuery] PagedQuery query, CancellationToken ct) =>
        Ok(await gatherings.MineAsync(currentUser.UserId ?? throw new UnauthorizedException("Not authenticated."), query, ct));

    [HttpGet("{id:guid}")]
    [RequirePermission(Permissions.AttendanceManage)]
    [ProducesResponseType(typeof(GatheringDto), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<GatheringDto>> Get(Guid id, CancellationToken ct) =>
        Ok(await gatherings.GetAsync(id, ct));

    [HttpPost]
    [RequirePermission(Permissions.AttendanceManage)]
    [ProducesResponseType(typeof(GatheringDto), StatusCodes.Status201Created)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<IActionResult> Create(CreateGatheringRequest request, CancellationToken ct)
    {
        var created = await gatherings.CreateAsync(request, ct);
        return CreatedAtAction(nameof(Get), new { id = created.Id }, created);
    }

    [HttpPut("{id:guid}")]
    [RequirePermission(Permissions.AttendanceManage)]
    [ProducesResponseType(typeof(GatheringDto), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<ActionResult<GatheringDto>> Update(Guid id, UpdateGatheringRequest request, CancellationToken ct) =>
        Ok(await gatherings.UpdateAsync(id, request, ct));

    // Soft delete; the gathering's attendance is hidden with it
    [HttpDelete("{id:guid}")]
    [RequirePermission(Permissions.AttendanceManage)]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> Delete(Guid id, CancellationToken ct)
    {
        await gatherings.DeleteAsync(id, ct);
        return NoContent();
    }

    [HttpGet("{id:guid}/attendance")]
    [RequirePermission(Permissions.AttendanceManage)]
    [ProducesResponseType(typeof(PagedResult<AttendeeDto>), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<PagedResult<AttendeeDto>>> ListAttendance(Guid id, [FromQuery] PagedQuery query, CancellationToken ct) =>
        Ok(await gatherings.ListAttendanceAsync(id, query, ct));

    // Send the COMPLETE list of members who were present (plus the rowVersion you received).
    // Safe to repeat. A 409 means someone else saved attendance first: reload and retry.
    [HttpPut("{id:guid}/attendance")]
    [RequirePermission(Permissions.AttendanceManage)]
    [ProducesResponseType(typeof(AttendanceResultDto), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<ActionResult<AttendanceResultDto>> SetAttendance(Guid id, SetAttendanceRequest request, CancellationToken ct) =>
        Ok(await gatherings.SetAttendanceAsync(id, request, ct));
}
