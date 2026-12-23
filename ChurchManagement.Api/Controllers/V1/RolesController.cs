using Asp.Versioning;
using ChurchManagement.Api.Dtos;
using ChurchManagement.Api.Helpers;
using ChurchManagement.Api.Models;
using ChurchManagement.Api.Services;
using ChurchManagement.Api.Services.Platform;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace ChurchManagement.Api.Controllers.V1;

// The church's roles and what each can do. Changing them needs the roles.manage ability; people who manage accounts may also read them to pick a role.
[ApiController]
[ApiVersion("1.0")]
[Route("api/v{version:apiVersion}/roles")]
[Produces("application/json")]
public class RolesController(IChurchRoleService roles, IEntitlementService entitlements) : ControllerBase
{
    [HttpGet]
    [RequirePermission(Permissions.RolesManage, Permissions.UsersManage)]
    [ProducesResponseType(typeof(IReadOnlyList<RoleDto>), StatusCodes.Status200OK)]
    public async Task<ActionResult<IReadOnlyList<RoleDto>>> List(CancellationToken ct) => Ok(await roles.ListAsync(ct));

    // Everything a role can be allowed to do, grouped for display
    [HttpGet("permissions")]
    [RequirePermission(Permissions.RolesManage, Permissions.UsersManage)]
    [ProducesResponseType(typeof(IReadOnlyList<PermissionDto>), StatusCodes.Status200OK)]
    public ActionResult<IReadOnlyList<PermissionDto>> ListPermissions() => Ok(roles.Catalogue());

    [HttpPost]
    [RequirePermission(Permissions.RolesManage)]
    [ProducesResponseType(typeof(RoleDto), StatusCodes.Status201Created)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<ActionResult<RoleDto>> Create(SaveRoleRequest request, CancellationToken ct)
    {
        await entitlements.RequireCustomRolesAsync(ct);
        var created = await roles.CreateAsync(request, ct);
        return Created($"api/v1/roles/{created.Id}", created);
    }

    [HttpPut("{id:guid}")]
    [RequirePermission(Permissions.RolesManage)]
    [ProducesResponseType(typeof(RoleDto), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<ActionResult<RoleDto>> Update(Guid id, SaveRoleRequest request, CancellationToken ct) =>
        Ok(await roles.UpdateAsync(id, request, ct));

    [HttpDelete("{id:guid}")]
    [RequirePermission(Permissions.RolesManage)]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<IActionResult> Delete(Guid id, CancellationToken ct)
    {
        await roles.DeleteAsync(id, ct);
        return NoContent();
    }
}
