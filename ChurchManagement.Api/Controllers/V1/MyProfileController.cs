using Asp.Versioning;
using ChurchManagement.Api.Dtos;
using ChurchManagement.Api.Helpers;
using ChurchManagement.Api.Services;
using Microsoft.AspNetCore.Mvc;

namespace ChurchManagement.Api.Controllers.V1;

// What a logged-in member can do with THEIR OWN record. The member is always found from the token,
// never from an id in the URL, so one member can never reach another member's data.
[ApiController]
[ApiVersion("1.0")]
[Route("api/v{version:apiVersion}/members/me")]
[Produces("application/json")]
public class MyProfileController(IMemberService members, ICurrentUser currentUser) : ControllerBase
{
    [HttpGet]
    [ProducesResponseType(typeof(MemberDto), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<MemberDto>> Get(CancellationToken ct) =>
        Ok(await members.GetAsync(await MyMemberId(ct), ct));

    // Phone, email and address only
    [HttpPut]
    [ProducesResponseType(typeof(MemberDto), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<ActionResult<MemberDto>> Update(UpdateMyProfileRequest request, CancellationToken ct) =>
        Ok(await members.UpdateMineAsync(UserId(), request, ct));

    [HttpPost("photo")]
    [Consumes("multipart/form-data")]
    [RequestSizeLimit(3 * 1024 * 1024)]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    public async Task<IActionResult> UploadPhoto(IFormFile file, CancellationToken ct)
    {
        await using var stream = file.OpenReadStream();
        await members.SetPhotoAsync(await MyMemberId(ct), stream, file.Length, ct);
        return NoContent();
    }

    [HttpGet("photo")]
    [ProducesResponseType(typeof(FileResult), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> DownloadPhoto(CancellationToken ct)
    {
        var (content, contentType) = await members.GetPhotoAsync(await MyMemberId(ct), ct);
        Response.Headers.CacheControl = "private, max-age=300";
        return File(content, contentType);
    }

    [HttpDelete("photo")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    public async Task<IActionResult> DeletePhoto(CancellationToken ct)
    {
        await members.DeletePhotoAsync(await MyMemberId(ct), ct);
        return NoContent();
    }

    private Guid UserId() => currentUser.UserId ?? throw new UnauthorizedException("Not authenticated.");
    private Task<Guid> MyMemberId(CancellationToken ct) => members.GetMemberIdForUserAsync(UserId(), ct);
}
