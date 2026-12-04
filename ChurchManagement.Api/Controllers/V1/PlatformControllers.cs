using Asp.Versioning;
using ChurchManagement.Api.Dtos;
using ChurchManagement.Api.Helpers;
using ChurchManagement.Api.Models;
using ChurchManagement.Api.Services.Platform;
using ChurchManagement.Api.Services.Sms;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace ChurchManagement.Api.Controllers.V1;

// The back office: only the platform's own administrator (role SuperAdmin) can use it.
[ApiController]
[ApiVersion("1.0")]
[Route("api/v{version:apiVersion}/platform")]
[Authorize(Policy = Policies.PlatformAdmin)]
[Produces("application/json")]
public class PlatformController(IPlatformService platform, IPlatformSmsService sms, ISmsWalletService wallet, IPlanRequestService planRequests) : ControllerBase
{
    [HttpGet("summary")]
    public async Task<ActionResult<PlatformSummaryDto>> Summary(CancellationToken ct) => Ok(await platform.SummaryAsync(ct));

    // Provider credit left, and each church's texts this month
    [HttpGet("sms")]
    public async Task<ActionResult<PlatformSmsDto>> Sms(CancellationToken ct) => Ok(await sms.GetAsync(ct));

    // The platform owner's own "credit is low" level (null puts it back to the default)
    [HttpPut("sms/warning")]
    public async Task<ActionResult<PlatformSmsDto>> SetSmsWarning(SetSmsWarningRequest request, CancellationToken ct) =>
        Ok(await sms.SetWarningAsync(request.LowBalanceWarning, ct));

    // ----- plans -----

    [HttpGet("plans")]
    public async Task<ActionResult<IReadOnlyList<PlanDto>>> Plans(CancellationToken ct) => Ok(await platform.ListPlansAsync(ct));

    [HttpPost("plans")]
    [ProducesResponseType(typeof(PlanDto), StatusCodes.Status201Created)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<IActionResult> CreatePlan(PlanRequest request, CancellationToken ct)
    {
        var plan = await platform.CreatePlanAsync(request, ct);
        return Created($"/api/v1/platform/plans/{plan.Id}", plan);
    }

    [HttpPut("plans/{id:guid}")]
    public async Task<ActionResult<PlanDto>> UpdatePlan(Guid id, PlanRequest request, CancellationToken ct) =>
        Ok(await platform.UpdatePlanAsync(id, request, ct));

    // Only a plan with no church on it
    [HttpDelete("plans/{id:guid}")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<IActionResult> DeletePlan(Guid id, CancellationToken ct)
    {
        await platform.DeletePlanAsync(id, ct);
        return NoContent();
    }

    // ----- churches asking to change plan -----

    [HttpGet("plan-requests")]
    public async Task<ActionResult<IReadOnlyList<PlanRequestDto>>> PlanRequests([FromQuery] bool pending, CancellationToken ct) =>
        Ok(await planRequests.ListAsync(pending, ct));

    [HttpPost("plan-requests/{id:guid}/approve")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<IActionResult> ApprovePlanRequest(Guid id, CancellationToken ct)
    {
        await planRequests.ApproveAsync(id, ct);
        return NoContent();
    }

    [HttpPost("plan-requests/{id:guid}/decline")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<IActionResult> DeclinePlanRequest(Guid id, DeclinePlanRequest request, CancellationToken ct)
    {
        await planRequests.DeclineAsync(id, request.Reason, ct);
        return NoContent();
    }

    // ----- churches -----

    [HttpGet("churches")]
    public async Task<ActionResult<PagedResult<TenantListItemDto>>> Churches([FromQuery] TenantListQuery query, CancellationToken ct) =>
        Ok(await platform.ListTenantsAsync(query, ct));

    [HttpGet("churches/{id:guid}")]
    public async Task<ActionResult<TenantDto>> Church(Guid id, CancellationToken ct) => Ok(await platform.GetTenantAsync(id, ct));

    [HttpPost("churches")]
    [ProducesResponseType(typeof(TenantDto), StatusCodes.Status201Created)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<IActionResult> CreateChurch(CreateTenantRequest request, CancellationToken ct)
    {
        var tenant = await platform.CreateTenantAsync(request, ct);
        return Created($"/api/v1/platform/churches/{tenant.Id}", tenant);
    }

    [HttpPut("churches/{id:guid}")]
    public async Task<ActionResult<TenantDto>> UpdateChurch(Guid id, UpdateTenantRequest request, CancellationToken ct) =>
        Ok(await platform.UpdateTenantAsync(id, request, ct));

    // Add (plus) or take away (minus) prepaid text credit for a church
    [HttpPost("churches/{id:guid}/sms-credit")]
    [ProducesResponseType(typeof(SmsWalletDto), StatusCodes.Status200OK)]
    public async Task<ActionResult<SmsWalletDto>> AdjustSmsCredit(Guid id, AdjustSmsCreditRequest request, CancellationToken ct) =>
        Ok(await wallet.AdjustAsync(id, request.Amount, request.Note, ct));

    // Set (or remove) the church's own text-message sender ID. Needs a plan that includes it.
    [HttpPut("churches/{id:guid}/sms-sender")]
    public async Task<ActionResult<TenantDto>> SetSmsSender(Guid id, SetSmsSenderRequest request, CancellationToken ct) =>
        Ok(await platform.SetSmsSenderAsync(id, request, ct));

    [HttpPost("churches/{id:guid}/plan")]
    public async Task<ActionResult<TenantDto>> ChangePlan(Guid id, ChangePlanRequest request, CancellationToken ct) =>
        Ok(await platform.ChangePlanAsync(id, request, ct));

    [HttpPost("churches/{id:guid}/payments")]
    public async Task<ActionResult<TenantDto>> RecordPayment(Guid id, RecordPaymentRequest request, CancellationToken ct) =>
        Ok(await platform.RecordPaymentAsync(id, request, ct));

    [HttpPost("churches/{id:guid}/suspend")]
    public async Task<ActionResult<TenantDto>> Suspend(Guid id, ReasonRequest request, CancellationToken ct) =>
        Ok(await platform.SuspendAsync(id, request.Reason, ct));

    [HttpPost("churches/{id:guid}/reactivate")]
    public async Task<ActionResult<TenantDto>> Reactivate(Guid id, CancellationToken ct) =>
        Ok(await platform.ReactivateAsync(id, ct));

    [HttpPost("churches/{id:guid}/cancel")]
    public async Task<ActionResult<TenantDto>> Cancel(Guid id, ReasonRequest request, CancellationToken ct) =>
        Ok(await platform.CancelAsync(id, request.Reason, ct));
}

// What the signed-in church may do under its plan. Any signed-in user can read it.
[ApiController]
[ApiVersion("1.0")]
[Route("api/v{version:apiVersion}/entitlements")]
[Authorize]
[Produces("application/json")]
public class EntitlementsController(IEntitlementService entitlements) : ControllerBase
{
    [HttpGet]
    public async Task<ActionResult<EntitlementsDto>> Get(CancellationToken ct) =>
        // The platform administrator is not a church user: nothing is restricted for them
        User.IsInRole(Roles.SuperAdmin) ? Ok(new EntitlementsDto()) : Ok(await entitlements.GetWithUsageAsync(ct));
}
