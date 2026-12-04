using Asp.Versioning;
using ChurchManagement.Api.Dtos;
using ChurchManagement.Api.Helpers;
using ChurchManagement.Api.Models;
using ChurchManagement.Api.Services.Platform;
using Microsoft.AspNetCore.Mvc;

namespace ChurchManagement.Api.Controllers.V1;

// The church's own plan: what it is using, the plans on offer, and asking to change.
// Works while a church is read-only (see SubscriptionGuardMiddleware), so an ended subscription can still ask for another plan.
[ApiController]
[ApiVersion("1.0")]
[Route("api/v{version:apiVersion}/plan")]
[RequirePermission(Permissions.ChurchProfile)]
[Produces("application/json")]
public class PlanController(IPlanRequestService plans) : ControllerBase
{
    [HttpGet]
    public async Task<ActionResult<PlanOverviewDto>> Get(CancellationToken ct) => Ok(await plans.OverviewAsync(ct));

    [HttpPost("request")]
    [ProducesResponseType(typeof(PlanOverviewDto), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    public async Task<ActionResult<PlanOverviewDto>> Ask(CreatePlanChangeRequest request, CancellationToken ct) =>
        Ok(await plans.RequestAsync(request.PlanCode, ct));

    [HttpDelete("request")]
    [ProducesResponseType(typeof(PlanOverviewDto), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<PlanOverviewDto>> Cancel(CancellationToken ct) => Ok(await plans.CancelAsync(ct));
}
