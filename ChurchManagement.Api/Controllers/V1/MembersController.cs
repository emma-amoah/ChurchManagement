using Asp.Versioning;
using ChurchManagement.Api.Helpers;
using ChurchManagement.Api.Models;
using ChurchManagement.Api.Dtos;
using ChurchManagement.Api.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace ChurchManagement.Api.Controllers.V1;

// Member records. Staff (Admin, Pastor) manage them; the Treasurer can only use the lookup
[ApiController]
[ApiVersion("1.0")]
[Route("api/v{version:apiVersion}/members")]
[Produces("application/json")]
public class MembersController(IMemberService members) : ControllerBase
{
    [HttpGet]
    [RequirePermission(Permissions.MembersView)]
    [ProducesResponseType(typeof(PagedResult<MemberDto>), StatusCodes.Status200OK)]
    public async Task<ActionResult<PagedResult<MemberDto>>> List([FromQuery] MemberListQuery query, CancellationToken ct) =>
        Ok(await members.ListAsync(query, ct));

    // Short id + name list (max 20) for pickers, e.g. when the Treasurer records giving
    [HttpGet("lookup")]
    [RequirePermission(Permissions.MembersLookup)]
    [ProducesResponseType(typeof(IReadOnlyList<MemberLookupDto>), StatusCodes.Status200OK)]
    public async Task<ActionResult<IReadOnlyList<MemberLookupDto>>> Lookup([FromQuery] string? q, CancellationToken ct) =>
        Ok(await members.LookupAsync(q, ct));

    [HttpGet("{id:guid}")]
    [RequirePermission(Permissions.MembersView)]
    [ProducesResponseType(typeof(MemberDto), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<MemberDto>> Get(Guid id, CancellationToken ct) =>
        Ok(await members.GetAsync(id, ct));

    [HttpPost]
    [RequirePermission(Permissions.MembersEdit)]
    [ProducesResponseType(typeof(MemberDto), StatusCodes.Status201Created)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<IActionResult> Create(CreateMemberRequest request, CancellationToken ct)
    {
        var created = await members.CreateAsync(request, ct);
        return CreatedAtAction(nameof(Get), new { id = created.Id }, created);
    }

    // Send the rowVersion you received. A 409 means someone else saved first: reload and retry
    [HttpPut("{id:guid}")]
    [RequirePermission(Permissions.MembersEdit)]
    [ProducesResponseType(typeof(MemberDto), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<ActionResult<MemberDto>> Update(Guid id, UpdateMemberRequest request, CancellationToken ct) =>
        Ok(await members.UpdateAsync(id, request, ct));

    // Archives the member (soft delete). Nothing is physically removed
    [HttpDelete("{id:guid}")]
    [RequirePermission(Permissions.MembersEdit)]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> Archive(Guid id, CancellationToken ct)
    {
        await members.ArchiveAsync(id, ct);
        return NoContent();
    }

    [HttpPost("{id:guid}/restore")]
    [RequirePermission(Permissions.MembersAdmin)]
    [ProducesResponseType(typeof(MemberDto), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<ActionResult<MemberDto>> Restore(Guid id, CancellationToken ct) =>
        Ok(await members.RestoreAsync(id, ct));

    // Connects a login account to this member record
    [HttpPut("{id:guid}/user-link")]
    [RequirePermission(Permissions.MembersAdmin)]
    [ProducesResponseType(typeof(MemberDto), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<ActionResult<MemberDto>> LinkUser(Guid id, LinkUserRequest request, CancellationToken ct) =>
        Ok(await members.LinkUserAsync(id, request.UserId, ct));

    [HttpDelete("{id:guid}/user-link")]
    [RequirePermission(Permissions.MembersAdmin)]
    [ProducesResponseType(typeof(MemberDto), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<MemberDto>> UnlinkUser(Guid id, CancellationToken ct) =>
        Ok(await members.UnlinkUserAsync(id, ct));

    // Upload a JPEG or PNG (max 2 MB by default). Replaces any existing photo
    [HttpPost("{id:guid}/photo")]
    [RequirePermission(Permissions.MembersEdit)]
    [Consumes("multipart/form-data")]
    [RequestSizeLimit(3 * 1024 * 1024)]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> UploadPhoto(Guid id, IFormFile file, CancellationToken ct)
    {
        await using var stream = file.OpenReadStream();
        await members.SetPhotoAsync(id, stream, file.Length, ct);
        return NoContent();
    }

    [HttpGet("{id:guid}/photo")]
    [RequirePermission(Permissions.MembersView)]
    [ProducesResponseType(typeof(FileResult), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> DownloadPhoto(Guid id, CancellationToken ct)
    {
        var (content, contentType) = await members.GetPhotoAsync(id, ct);
        Response.Headers.CacheControl = "private, max-age=300";
        return File(content, contentType);
    }

    [HttpDelete("{id:guid}/photo")]
    [RequirePermission(Permissions.MembersEdit)]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> DeletePhoto(Guid id, CancellationToken ct)
    {
        await members.DeletePhotoAsync(id, ct);
        return NoContent();
    }
}
