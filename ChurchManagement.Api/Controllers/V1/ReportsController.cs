using Asp.Versioning;
using ChurchManagement.Api.Helpers;
using ChurchManagement.Api.Dtos;
using ChurchManagement.Api.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace ChurchManagement.Api.Controllers.V1;

// Read-only reports, each backed by a stored procedure (see sql/procedures and docs/DESIGN.md)
[ApiController]
[ApiVersion("1.0")]
[Route("api/v{version:apiVersion}/reports")]
[Produces("application/json")]
public class ReportsController(IReportService reports) : ControllerBase
{
    // Headline numbers. Giving figures are totals only, never individual gifts
    [HttpGet("dashboard")]
    [Authorize(Policy = Policies.DirectoryReaders)]
    [ProducesResponseType(typeof(DashboardDto), StatusCodes.Status200OK)]
    public async Task<ActionResult<DashboardDto>> Dashboard(CancellationToken ct) =>
        Ok(await reports.DashboardAsync(ct));

    [HttpGet("attendance-summary")]
    [Authorize(Policy = Policies.PastoralStaff)]
    [ProducesResponseType(typeof(AttendanceSummaryDto), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    public async Task<ActionResult<AttendanceSummaryDto>> AttendanceSummary([FromQuery] DateRangeQuery range, CancellationToken ct) =>
        Ok(await reports.AttendanceSummaryAsync(range, ct));

    [HttpGet("giving-summary")]
    [Authorize(Policy = Policies.DirectoryReaders)]
    [ProducesResponseType(typeof(GivingSummaryDto), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    public async Task<ActionResult<GivingSummaryDto>> GivingSummary([FromQuery] DateRangeQuery range, CancellationToken ct) =>
        Ok(await reports.GivingSummaryAsync(range, ct));

    // Giving per day (short ranges) or per week (long ranges) for the chart on the Reports page. Totals only.
    [HttpGet("giving-timeline")]
    [Authorize(Policy = Policies.DirectoryReaders)]
    [ProducesResponseType(typeof(GivingTimelineDto), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    public async Task<ActionResult<GivingTimelineDto>> GivingTimeline([FromQuery] DateRangeQuery range, CancellationToken ct) =>
        Ok(await reports.GivingTimelineAsync(range, ct));

    // Month-end counts and giving totals for the dashboard's trend lines, in one call. Totals only.
    [HttpGet("trends")]
    [Authorize(Policy = Policies.DirectoryReaders)]
    [ProducesResponseType(typeof(TrendsDto), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    public async Task<ActionResult<TrendsDto>> Trends([FromQuery] int months = 6, CancellationToken ct = default) =>
        Ok(await reports.TrendsAsync(months, ct));

    // Housekeeping: deletes old expired/revoked refresh tokens
    [HttpPost("purge-tokens")]
    [Authorize(Policy = Policies.AdminOnly)]
    [ProducesResponseType(typeof(PurgeTokensResult), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    public async Task<ActionResult<PurgeTokensResult>> PurgeTokens(PurgeTokensRequest request, CancellationToken ct) =>
        Ok(await reports.PurgeTokensAsync(request.RetainDays, ct));
}
