using Asp.Versioning;
using ChurchManagement.Api.Dtos;
using ChurchManagement.Api.Services.Platform;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;

namespace ChurchManagement.Api.Controllers.V1;

// A church signs itself up for the free trial. Public, so every call is rate limited.
[ApiController]
[ApiVersion("1.0")]
[Route("api/v{version:apiVersion}/signup")]
[AllowAnonymous]
[EnableRateLimiting("auth")]
[Produces("application/json")]
public class SignupController(ISignupService signup) : ControllerBase
{
    // For the live "is this code free?" hint while typing
    [HttpGet("code")]
    [ProducesResponseType(typeof(CodeAvailabilityDto), StatusCodes.Status200OK)]
    public async Task<ActionResult<CodeAvailabilityDto>> Code([FromQuery] string code, CancellationToken ct) =>
        Ok(await signup.CheckCodeAsync(code ?? string.Empty, ct));

    // The plans on offer, for the comparison on the sign-up page and in Settings
    [HttpGet("plans")]
    [EnableRateLimiting("public-read")]   // its own allowance: looking at prices must not use up the sign-in attempts
    [ProducesResponseType(typeof(IReadOnlyList<PublicPlanDto>), StatusCodes.Status200OK)]
    public async Task<ActionResult<IReadOnlyList<PublicPlanDto>>> Plans(CancellationToken ct) => Ok(await signup.ListPlansAsync(ct));

    [HttpPost]
    [ProducesResponseType(typeof(SignUpResponse), StatusCodes.Status201Created)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<ActionResult<SignUpResponse>> SignUp(SignUpRequest request, CancellationToken ct) =>
        Created(string.Empty, await signup.SignUpAsync(request, ct));

    [HttpPost("verify")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    public async Task<IActionResult> Verify(VerifyEmailRequest request, CancellationToken ct)
    {
        await signup.VerifyEmailAsync(request, ct);
        return NoContent();
    }

    [HttpPost("resend")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    public async Task<IActionResult> Resend(ResendVerificationRequest request, CancellationToken ct)
    {
        await signup.ResendVerificationAsync(request.Email, ct);
        return NoContent();
    }
}
