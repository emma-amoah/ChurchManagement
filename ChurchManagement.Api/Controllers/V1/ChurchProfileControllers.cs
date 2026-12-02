using ChurchManagement.Api.Services.Platform;
using Asp.Versioning;
using ChurchManagement.Api.Helpers;
using ChurchManagement.Api.Models;
using ChurchManagement.Api.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace ChurchManagement.Api.Controllers.V1;

// Public: the sign-in page needs the church's name and logo before anyone is signed in.
// It returns nothing private, only what the church chose to show.
[ApiController]
[ApiVersion("1.0")]
[Route("api/v{version:apiVersion}/branding")]
[AllowAnonymous]
public class BrandingController(IChurchProfileService profile, IEntitlementService entitlements) : ControllerBase
{
    [HttpGet]
    [ProducesResponseType(typeof(BrandingDto), StatusCodes.Status200OK)]
    public async Task<ActionResult<BrandingDto>> Get(CancellationToken ct)
    {
        // Without custom branding in the plan, everyone sees the Overseer name and logo
        if (!(await entitlements.GetAsync(ct)).AllowCustomBranding)
            return Ok(new BrandingDto(null, false, false, "0"));
        return Ok(await profile.GetAsync(ct));
    }

    // The picture itself. The version in the address changes with the logo, so it can be cached for a long time.
    [HttpGet("logo")]
    [ProducesResponseType(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> Logo([FromQuery] bool dark, CancellationToken ct)
    {
        if (!(await entitlements.GetAsync(ct)).AllowCustomBranding) return NotFound();
        var logo = await profile.GetLogoAsync(dark, ct);
        if (logo is null) return NotFound();
        Response.Headers.CacheControl = "public, max-age=31536000, immutable";
        Response.Headers["X-Content-Type-Options"] = "nosniff";
        return File(logo.Bytes, logo.ContentType);
    }
}

// Admin and Pastor edit the church's name and logo.
[ApiController]
[ApiVersion("1.0")]
[Route("api/v{version:apiVersion}/church-profile")]
[RequirePermission(Permissions.ChurchProfile)]
[Produces("application/json")]
public class ChurchProfileController(IChurchProfileService profile) : ControllerBase
{
    [HttpGet]
    public async Task<ActionResult<BrandingDto>> Get(CancellationToken ct) => Ok(await profile.GetAsync(ct));

    [HttpPut]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    public async Task<ActionResult<BrandingDto>> Update(UpdateChurchProfileRequest request, CancellationToken ct) =>
        Ok(await profile.UpdateNameAsync(request, ct));

    [HttpPost("logo")]
    [RequestSizeLimit(ImageSniffer.MaxBytes + 64 * 1024)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    public async Task<ActionResult<BrandingDto>> UploadLogo(IFormFile file, [FromQuery] bool dark, CancellationToken ct)
    {
        await using var stream = file.OpenReadStream();
        return Ok(await profile.SetLogoAsync(stream, dark, ct));
    }

    [HttpDelete("logo")]
    public async Task<ActionResult<BrandingDto>> RemoveLogo([FromQuery] bool dark, CancellationToken ct) =>
        Ok(await profile.RemoveLogoAsync(dark, ct));
}
