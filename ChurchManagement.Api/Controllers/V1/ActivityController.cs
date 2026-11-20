using Asp.Versioning;
using ChurchManagement.Api.Dtos;
using ChurchManagement.Api.Helpers;
using ChurchManagement.Api.Models;
using ChurchManagement.Api.Services.Activity;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace ChurchManagement.Api.Controllers.V1;

// What churches have been doing (last few days), for troubleshooting. Platform administrator only.
[ApiController]
[ApiVersion("1.0")]
[Route("api/v{version:apiVersion}/platform/activity")]
[Authorize(Policy = Policies.PlatformAdmin)]
[Produces("application/json")]
public class ActivityController(IActivityLogService activity) : ControllerBase
{
    [HttpGet]
    public async Task<ActionResult<PagedResult<ActivityLogDto>>> List([FromQuery] ActivityLogQuery query, CancellationToken ct) =>
        Ok(await activity.ListAsync(query, ct));

    [HttpGet("summary")]
    public async Task<ActionResult<ActivitySummaryDto>> Summary([FromQuery] Guid? tenantId, CancellationToken ct) =>
        Ok(await activity.SummaryAsync(tenantId, ct));

    [HttpGet("{id:guid}")]
    public async Task<ActionResult<ActivityLogDetailDto>> Get(Guid id, CancellationToken ct) => Ok(await activity.GetAsync(id, ct));
}
