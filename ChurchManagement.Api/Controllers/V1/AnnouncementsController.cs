using Asp.Versioning;
using ChurchManagement.Api.Dtos;
using ChurchManagement.Api.Helpers;
using ChurchManagement.Api.Models;
using ChurchManagement.Api.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace ChurchManagement.Api.Controllers.V1;

// Notices from the leadership. Every signed-in user reads the current ones; only Admin and Pastor write them.
[ApiController]
[ApiVersion("1.0")]
[Route("api/v{version:apiVersion}/announcements")]
[Produces("application/json")]
public class AnnouncementsController(IAnnouncementService announcements) : ControllerBase
{
    private bool CanManage => PermissionCheck.Has(User, Permissions.AnnouncementsManage);

    // Pinned first, then newest. Expired ones are left out unless Admin or Pastor asks for them (includeExpired=true).
    [HttpGet]
    [ProducesResponseType(typeof(PagedResult<AnnouncementDto>), StatusCodes.Status200OK)]
    public async Task<ActionResult<PagedResult<AnnouncementDto>>> List([FromQuery] AnnouncementListQuery query, CancellationToken ct) =>
        Ok(await announcements.ListAsync(query, CanManage, ct));

    [HttpGet("{id:guid}")]
    [ProducesResponseType(typeof(AnnouncementDto), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<AnnouncementDto>> Get(Guid id, CancellationToken ct) =>
        Ok(await announcements.GetAsync(id, CanManage, ct));

    [HttpPost]
    [RequirePermission(Permissions.AnnouncementsManage)]
    [ProducesResponseType(typeof(AnnouncementDto), StatusCodes.Status201Created)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    public async Task<IActionResult> Create(CreateAnnouncementRequest request, CancellationToken ct)
    {
        var created = await announcements.CreateAsync(request, ct);
        return CreatedAtAction(nameof(Get), new { id = created.Id }, created);
    }

    [HttpPut("{id:guid}")]
    [RequirePermission(Permissions.AnnouncementsManage)]
    [ProducesResponseType(typeof(AnnouncementDto), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<ActionResult<AnnouncementDto>> Update(Guid id, UpdateAnnouncementRequest request, CancellationToken ct) =>
        Ok(await announcements.UpdateAsync(id, request, ct));

    // Soft delete
    [HttpDelete("{id:guid}")]
    [RequirePermission(Permissions.AnnouncementsManage)]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> Delete(Guid id, CancellationToken ct)
    {
        await announcements.DeleteAsync(id, ct);
        return NoContent();
    }
}
