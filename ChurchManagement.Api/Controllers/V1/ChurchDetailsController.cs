using Asp.Versioning;
using ChurchManagement.Api.Data;
using ChurchManagement.Api.Dtos;
using ChurchManagement.Api.Helpers;
using ChurchManagement.Api.Models;
using ChurchManagement.Api.Services.Platform;
using ChurchManagement.Api.Services.Tenancy;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace ChurchManagement.Api.Controllers.V1;

// The signed-in church's location and date founded. Only ever the caller's own church.
[ApiController]
[ApiVersion("1.0")]
[Route("api/v{version:apiVersion}/church-details")]
[RequirePermission(Permissions.ChurchProfile)]
[Produces("application/json")]
public class ChurchDetailsController(AppDbContext db, ITenantContext tenant, TimeProvider time) : ControllerBase
{
    [HttpGet]
    [ProducesResponseType(typeof(ChurchDetailsDto), StatusCodes.Status200OK)]
    public async Task<ActionResult<ChurchDetailsDto>> Get(CancellationToken ct)
    {
        var id = tenant.Require();
        var church = await db.Tenants.AsNoTracking().FirstOrDefaultAsync(t => t.Id == id, ct)
                     ?? throw new NotFoundException("Church not found.");
        return Ok(ToDto(church));
    }

    [HttpPut]
    [ProducesResponseType(typeof(ChurchDetailsDto), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    public async Task<ActionResult<ChurchDetailsDto>> Update(UpdateChurchDetailsRequest r, CancellationToken ct)
    {
        var id = tenant.Require();
        var church = await db.Tenants.FirstOrDefaultAsync(t => t.Id == id, ct)
                     ?? throw new NotFoundException("Church not found.");
        var today = DateOnly.FromDateTime(time.GetUtcNow().UtcDateTime);
        ChurchDetailRules.Apply(church, r.FoundedOn, r.Region, r.Town, r.Area, required: true, today);
        await db.SaveChangesAsync(ct);
        return Ok(ToDto(church));
    }

    private static ChurchDetailsDto ToDto(Models.Entities.Tenant t) => new()
    {
        FoundedOn = t.FoundedOn, Region = t.Region, Town = t.Town, Area = t.Area, MemberIdPrefix = t.MemberIdPrefix
    };
}
