using Asp.Versioning;
using ChurchManagement.Api.Helpers;
using ChurchManagement.Api.Models;
using ChurchManagement.Api.Dtos;
using ChurchManagement.Api.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace ChurchManagement.Api.Controllers.V1;

[ApiController]
[ApiVersion("1.0")]
[Route("api/v{version:apiVersion}/households")]
[RequirePermission(Permissions.HouseholdsManage)]
[Produces("application/json")]
public class HouseholdsController(IHouseholdService households) : ControllerBase
{
    [HttpGet]
    [ProducesResponseType(typeof(PagedResult<HouseholdDto>), StatusCodes.Status200OK)]
    public async Task<ActionResult<PagedResult<HouseholdDto>>> List([FromQuery] HouseholdListQuery query, CancellationToken ct) =>
        Ok(await households.ListAsync(query, ct));

    [HttpGet("{id:guid}")]
    [ProducesResponseType(typeof(HouseholdDto), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<HouseholdDto>> Get(Guid id, CancellationToken ct) =>
        Ok(await households.GetAsync(id, ct));

    [HttpPost]
    [ProducesResponseType(typeof(HouseholdDto), StatusCodes.Status201Created)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<IActionResult> Create(CreateHouseholdRequest request, CancellationToken ct)
    {
        var created = await households.CreateAsync(request, ct);
        return CreatedAtAction(nameof(Get), new { id = created.Id }, created);
    }

    [HttpPut("{id:guid}")]
    [ProducesResponseType(typeof(HouseholdDto), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<ActionResult<HouseholdDto>> Update(Guid id, UpdateHouseholdRequest request, CancellationToken ct) =>
        Ok(await households.UpdateAsync(id, request, ct));

    // Soft delete. Refused with 409 while the household still has members
    [HttpDelete("{id:guid}")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<IActionResult> Delete(Guid id, CancellationToken ct)
    {
        await households.DeleteAsync(id, ct);
        return NoContent();
    }
}
