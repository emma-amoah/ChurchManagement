using Asp.Versioning;
using ChurchManagement.Api.Helpers;
using ChurchManagement.Api.Models;
using ChurchManagement.Api.Dtos;
using ChurchManagement.Api.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace ChurchManagement.Api.Controllers.V1;

// Any logged-in user can see the list of ministries. Creating or editing ministries is for Admin/Pastor.
// A ministry's roster is managed by Admin, Pastor, or a Leader of that same ministry.
[ApiController]
[ApiVersion("1.0")]
[Route("api/v{version:apiVersion}/ministries")]
[Produces("application/json")]
public class MinistriesController(
    IMinistryService ministries,
    IAuthorizationService authorization,
    ICurrentUser currentUser) : ControllerBase
{
    [HttpGet]
    [ProducesResponseType(typeof(PagedResult<MinistryDto>), StatusCodes.Status200OK)]
    public async Task<ActionResult<PagedResult<MinistryDto>>> List([FromQuery] MinistryListQuery query, CancellationToken ct) =>
        Ok(await ministries.ListAsync(query, ct));

    // The ministries the logged-in person currently belongs to
    [HttpGet("mine")]
    [ProducesResponseType(typeof(IReadOnlyList<MyMinistryDto>), StatusCodes.Status200OK)]
    public async Task<ActionResult<IReadOnlyList<MyMinistryDto>>> Mine(CancellationToken ct) =>
        Ok(await ministries.MineAsync(currentUser.UserId ?? throw new UnauthorizedException("Not authenticated."), ct));

    [HttpGet("{id:guid}")]
    [ProducesResponseType(typeof(MinistryDto), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<MinistryDto>> Get(Guid id, CancellationToken ct) =>
        Ok(await ministries.GetAsync(id, ct));

    [HttpPost]
    [RequirePermission(Permissions.MinistriesManage)]
    [ProducesResponseType(typeof(MinistryDto), StatusCodes.Status201Created)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<IActionResult> Create(CreateMinistryRequest request, CancellationToken ct)
    {
        var created = await ministries.CreateAsync(request, ct);
        return CreatedAtAction(nameof(Get), new { id = created.Id }, created);
    }

    [HttpPut("{id:guid}")]
    [RequirePermission(Permissions.MinistriesManage)]
    [ProducesResponseType(typeof(MinistryDto), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<ActionResult<MinistryDto>> Update(Guid id, UpdateMinistryRequest request, CancellationToken ct) =>
        Ok(await ministries.UpdateAsync(id, request, ct));

    [HttpDelete("{id:guid}")]
    [RequirePermission(Permissions.MinistriesManage)]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<IActionResult> Delete(Guid id, CancellationToken ct)
    {
        await ministries.DeleteAsync(id, ct);
        return NoContent();
    }

    [HttpGet("{id:guid}/members")]
    [ProducesResponseType(typeof(PagedResult<MinistryMemberDto>), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    public async Task<ActionResult<PagedResult<MinistryMemberDto>>> ListMembers(Guid id, [FromQuery] MinistryRosterQuery query, CancellationToken ct)
    {
        await EnsureManagerAsync(id);
        return Ok(await ministries.ListMembersAsync(id, query, ct));
    }

    [HttpPost("{id:guid}/members")]
    [ProducesResponseType(typeof(MinistryMemberDto), StatusCodes.Status201Created)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<IActionResult> AddMember(Guid id, AddMinistryMemberRequest request, CancellationToken ct)
    {
        await EnsureManagerAsync(id);
        var added = await ministries.AddMemberAsync(id, request, IsStaff(), ct);
        return StatusCode(StatusCodes.Status201Created, added);
    }

    [HttpPut("{id:guid}/members/{memberId:guid}")]
    [ProducesResponseType(typeof(MinistryMemberDto), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<ActionResult<MinistryMemberDto>> ChangeRole(Guid id, Guid memberId, ChangeMinistryRoleRequest request, CancellationToken ct)
    {
        await EnsureManagerAsync(id);
        return Ok(await ministries.ChangeRoleAsync(id, memberId, request, IsStaff(), ct));
    }

    // Marks the member as having left (their history is kept)
    [HttpDelete("{id:guid}/members/{memberId:guid}")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> RemoveMember(Guid id, Guid memberId, CancellationToken ct)
    {
        await EnsureManagerAsync(id);
        await ministries.RemoveMemberAsync(id, memberId, IsStaff(), ct);
        return NoContent();
    }

    private bool IsStaff() => PermissionCheck.Has(User, Permissions.MinistriesManage);

    private async Task EnsureManagerAsync(Guid ministryId)
    {
        var result = await authorization.AuthorizeAsync(User, ministryId, Policies.MinistryManager);
        if (!result.Succeeded)
            throw new ForbiddenException("Only an admin, a pastor, or a leader of this ministry can do this.");
    }
}
