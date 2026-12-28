using ChurchManagement.Api.Data;
using ChurchManagement.Api.Dtos;
using ChurchManagement.Api.Helpers;
using ChurchManagement.Api.Models;
using ChurchManagement.Api.Models.Entities;
using ChurchManagement.Api.Services.Tenancy;
using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;

namespace ChurchManagement.Api.Services;

// The church's roles: who can do what. Edited by people who hold the roles.manage ability.
public interface IChurchRoleService
{
    IReadOnlyList<PermissionDto> Catalogue();
    Task<IReadOnlyList<RoleDto>> ListAsync(CancellationToken ct);
    Task<RoleDto> CreateAsync(SaveRoleRequest request, CancellationToken ct);
    Task<RoleDto> UpdateAsync(Guid id, SaveRoleRequest request, CancellationToken ct);
    Task DeleteAsync(Guid id, CancellationToken ct);
}

public class ChurchRoleService(AppDbContext db, ITenantContext tenant, IHttpContextAccessor http) : IChurchRoleService
{
    private const int MaxRoles = 30;

    // Without these two nobody could ever change roles again, so the Admin role always keeps them
    private static readonly string[] AdminMustKeep = [Permissions.UsersManage, Permissions.RolesManage];

    public IReadOnlyList<PermissionDto> Catalogue() => Permissions.Catalogue
        .Select(p => new PermissionDto { Key = p.Key, Group = p.Group, Label = p.Label, Description = p.Description })
        .ToList();

    public async Task<IReadOnlyList<RoleDto>> ListAsync(CancellationToken ct)
    {
        var roles = await db.ChurchRoles.AsNoTracking().ToListAsync(ct);
        var church = tenant.Require();
        var counts = await db.Users.AsNoTracking()
            .Where(u => u.TenantId == church && u.ChurchRoleId != null)
            .GroupBy(u => u.ChurchRoleId!.Value)
            .Select(g => new { Id = g.Key, Count = g.Count() })
            .ToDictionaryAsync(x => x.Id, x => x.Count, ct);

        // Built-in roles first, in their usual order, then the church's own by name
        return roles
            .OrderBy(r => r.IsSystem ? 0 : 1)
            .ThenBy(r => r.IsSystem ? Array.IndexOf(Roles.All, r.Name) : 0)
            .ThenBy(r => r.Name, StringComparer.CurrentCultureIgnoreCase)
            .Select(r => ToDto(r, counts.GetValueOrDefault(r.Id)))
            .ToList();
    }

    public async Task<RoleDto> CreateAsync(SaveRoleRequest request, CancellationToken ct)
    {
        var name = request.Name.Trim();
        var permissions = ValidPermissions(request.Permissions);
        EnsureCanManage(false, name, [], Permissions.Split(permissions));
        if (await db.ChurchRoles.CountAsync(ct) >= MaxRoles)
            throw new BadRequestException($"A church can have up to {MaxRoles} roles.");
        await EnsureNameFreeAsync(name, null, ct);

        var role = new ChurchRole
        {
            TenantId = tenant.Require(),
            Name = name,
            Description = Clean(request.Description),
            Permissions = permissions
        };
        db.ChurchRoles.Add(role);
        await db.SaveChangesAsync(ct);
        return ToDto(role, 0);
    }

    public async Task<RoleDto> UpdateAsync(Guid id, SaveRoleRequest request, CancellationToken ct)
    {
        var role = await db.ChurchRoles.FirstOrDefaultAsync(r => r.Id == id, ct)
                   ?? throw new NotFoundException("Role not found.");
        var name = request.Name.Trim();
        var permissions = ValidPermissions(request.Permissions);

        if (role.IsSystem && !string.Equals(name, role.Name, StringComparison.Ordinal))
            throw new BadRequestException($"The {role.Name} role keeps its name, but you can change what it can do.");
        EnsureCanManage(role.IsSystem, role.Name, Permissions.Split(role.Permissions), Permissions.Split(permissions));
        if (!role.IsSystem) await EnsureNameFreeAsync(name, id, ct);

        if (role.IsSystem && role.Name == Roles.Admin)
        {
            var keep = Permissions.Split(permissions);
            if (AdminMustKeep.Any(k => !keep.Contains(k)))
                throw new BadRequestException("The Admin role must be able to manage accounts and roles, otherwise nobody could change them again.");
        }

        role.Description = Clean(request.Description);
        role.Permissions = permissions;
        if (!role.IsSystem) role.Name = name;
        await db.SaveChangesAsync(ct);

        var church = tenant.Require();
        var count = await db.Users.CountAsync(u => u.TenantId == church && u.ChurchRoleId == id, ct);
        return ToDto(role, count);
    }

    public async Task DeleteAsync(Guid id, CancellationToken ct)
    {
        var role = await db.ChurchRoles.FirstOrDefaultAsync(r => r.Id == id, ct)
                   ?? throw new NotFoundException("Role not found.");
        if (role.IsSystem) throw new BadRequestException($"The {role.Name} role is built in and cannot be deleted.");
        EnsureCanManage(false, role.Name, Permissions.Split(role.Permissions), []);

        var church = tenant.Require();
        var count = await db.Users.CountAsync(u => u.TenantId == church && u.ChurchRoleId == id, ct);
        if (count > 0)
            throw new ConflictException($"{count} {(count == 1 ? "person has" : "people have")} this role. Give them another role first.");

        db.ChurchRoles.Remove(role);
        await db.SaveChangesAsync(ct);
    }

    // Nobody may create, change, or delete a role stronger than their own, or touch the Admin role.
    // Skipped when there is no signed-in caller (internal set-up work and direct service tests).
    private void EnsureCanManage(bool targetIsSystem, string targetName, IReadOnlyList<string> existing, IReadOnlyList<string> next)
    {
        var caller = http.HttpContext?.User;
        if (caller?.Identity?.IsAuthenticated != true) return;

        var callerPermissions = PermissionCheck.AllFor(caller);
        if (!RoleGrantRules.CanManageRole(caller.IsInRole(Roles.Admin), callerPermissions, targetIsSystem, targetName, existing, next))
            throw new ForbiddenException("You can only manage roles whose abilities you have yourself. Ask an administrator.");
    }

    private async Task EnsureNameFreeAsync(string name, Guid? exceptId, CancellationToken ct)
    {
        if (await db.ChurchRoles.AnyAsync(r => r.Name == name && r.Id != exceptId, ct))
            throw new ConflictException("This church already has a role with that name.");
    }

    private static string ValidPermissions(IEnumerable<string> keys)
    {
        var list = keys.Select(k => k.Trim()).Where(k => k.Length > 0).Distinct().ToList();
        var unknown = list.Where(k => !Permissions.Keys.Contains(k)).ToList();
        if (unknown.Count > 0) throw new BadRequestException($"Unknown ability: {unknown[0]}.");
        return Permissions.Join(list);
    }

    private static string? Clean(string? s) => string.IsNullOrWhiteSpace(s) ? null : s.Trim();

    private static RoleDto ToDto(ChurchRole r, int users) => new()
    {
        Id = r.Id,
        Name = r.Name,
        Description = r.Description,
        IsSystem = r.IsSystem,
        Permissions = Permissions.Split(r.Permissions),
        UserCount = users
    };

    // What a signed-in account may do and what its role is called. An account not linked to a role yet gets the standard
    // abilities of its built-in role, so nobody loses access while roles are being set up.
    public static async Task<(string? Name, IReadOnlyList<string> Permissions)> ForUserAsync(
        AppDbContext db, ApplicationUser user, IEnumerable<string> identityRoles, CancellationToken ct)
    {
        if (user.ChurchRoleId is { } id)
        {
            var row = await db.ChurchRoles.IgnoreQueryFilters().AsNoTracking()
                .Where(r => r.Id == id && !r.IsDeleted)
                .Select(r => new { r.Name, r.Permissions }).FirstOrDefaultAsync(ct);
            if (row is not null) return (row.Name, Permissions.Split(row.Permissions));
        }

        var builtIn = Roles.All.FirstOrDefault(identityRoles.Contains);
        return builtIn is null ? (null, []) : (builtIn, Permissions.DefaultsFor(builtIn));
    }
}
