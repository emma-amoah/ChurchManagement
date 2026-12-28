using ChurchManagement.Api.Services.Activity;
using ChurchManagement.Api.Services.Platform;
using ChurchManagement.Api.Services.Tenancy;
using ChurchManagement.Api.Helpers;
using ChurchManagement.Api.Data;
using ChurchManagement.Api.Models;
using ChurchManagement.Api.Models.Entities;
using ChurchManagement.Api.Dtos;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;

namespace ChurchManagement.Api.Services;

public interface IUserService
{
    Task<PagedResult<UserDto>> ListAsync(UserListQuery query, CancellationToken ct);
    Task<UserDto> GetAsync(Guid id, CancellationToken ct);
    Task<UserDto> CreateAsync(CreateUserRequest request, CancellationToken ct);
    Task<UserDto> SetRoleAsync(Guid id, string role, Guid actorId, CancellationToken ct);
    Task<UserDto> SetActiveAsync(Guid id, bool isActive, Guid actorId, CancellationToken ct);
}

public class UserService(
    AppDbContext db,
    UserManager<ApplicationUser> userManager,
    TimeProvider time,
    ITenantContext tenant,
    IEntitlementService entitlements,
    IActivityLog activity,
    IHttpContextAccessor http,
    IAccountStatus accountStatus) : IUserService
{
    // Accounts are not filtered by AppDbContext (sign-in has to find them first), so every lookup by id checks the church here.
    // The platform account has no church, so a church can never see or change it, and it can still read itself.
    private void EnsureSameChurch(ApplicationUser user)
    {
        Guid? church = tenant.HasTenant ? tenant.TenantId : null;
        if (user.TenantId != church) throw new NotFoundException("User not found.");
    }

    // A role picked by name: one of the church's own roles. Anything but a built-in role is kept as plain "Member" in the
    // sign-in system, so the places that still look at the four fixed roles treat it as an ordinary member.
    private async Task<(Guid? Id, string Name, string IdentityRole)> ResolveRoleAsync(string name, CancellationToken ct)
    {
        var wanted = name.Trim();
        var row = await db.ChurchRoles.AsNoTracking().Where(r => r.Name == wanted)
            .Select(r => new { r.Id, r.Name, r.IsSystem }).FirstOrDefaultAsync(ct);
        if (row is not null) return (row.Id, row.Name, row.IsSystem ? row.Name : Roles.Member);

        // A church whose roles have not been set up yet can still use the four built-in names
        var builtIn = Roles.All.FirstOrDefault(r => r == wanted);
        if (builtIn is not null) return (null, builtIn, builtIn);
        throw new BadRequestException("That role does not exist.");
    }

    // Nobody may hand out more than they hold: see RoleGrantRules. Skipped when there is no signed-in caller (internal set-up work).
    private async Task EnsureCanGrantAsync((Guid? Id, string Name, string IdentityRole) chosen, CancellationToken ct)
    {
        var caller = http.HttpContext?.User;
        if (caller?.Identity?.IsAuthenticated != true) return;

        IReadOnlyList<string> rolePermissions = chosen.Id is { } id
            ? Permissions.Split(await db.ChurchRoles.AsNoTracking().Where(r => r.Id == id).Select(r => r.Permissions).FirstAsync(ct))
            : Permissions.DefaultsFor(chosen.IdentityRole);

        var callerPermissions = PermissionCheck.AllFor(caller);
        if (!RoleGrantRules.CanGrant(caller.IsInRole(Roles.Admin), callerPermissions, chosen.IdentityRole, rolePermissions))
            throw new ForbiddenException("You can only give a role whose abilities you have yourself. Ask an administrator.");
    }

    // Only an Admin may change an Admin account's role or active state. Skipped when there is no signed-in caller.
    private void EnsureCanActOnUser(IList<string> targetIdentityRoles)
    {
        var caller = http.HttpContext?.User;
        if (caller?.Identity?.IsAuthenticated != true) return;

        if (!RoleGrantRules.CanActOnUser(caller.IsInRole(Roles.Admin), targetIdentityRoles.Contains(Roles.Admin)))
            throw new ForbiddenException("Only an administrator can change an administrator's account.");
    }

    private async Task<string?> RoleNameAsync(ApplicationUser user, CancellationToken ct) =>
        user.ChurchRoleId is { } id
            ? await db.ChurchRoles.AsNoTracking().Where(r => r.Id == id).Select(r => r.Name).FirstOrDefaultAsync(ct)
            : null;

    public async Task<PagedResult<UserDto>> ListAsync(UserListQuery query, CancellationToken ct)
    {
        var users = db.Users.AsNoTracking();

        // Only this church's accounts. The platform account has no church, so it never appears here.
        var church = tenant.HasTenant ? tenant.TenantId : Guid.Empty;
        users = users.Where(u => u.TenantId == church);

        if (!string.IsNullOrWhiteSpace(query.Search))
        {
            var term = query.Search.Trim();
            users = users.Where(u => u.FullName.Contains(term) || u.Email!.Contains(term));
        }

        if (!string.IsNullOrWhiteSpace(query.Role))
        {
            var role = query.Role;
            users = users.Where(u =>
                db.ChurchRoles.Any(cr => cr.Id == u.ChurchRoleId && cr.Name == role) ||
                (u.ChurchRoleId == null && db.UserRoles.Any(ur =>
                    ur.UserId == u.Id && db.Roles.Any(r => r.Id == ur.RoleId && r.Name == role))));
        }

        var total = await users.CountAsync(ct);
        var page = await users
            .OrderBy(u => u.FullName).ThenBy(u => u.Id)
            .Skip(query.Skip).Take(query.Take)
            .ToListAsync(ct);

        // One query for the roles of the whole page (no N+1).
        var ids = page.Select(u => u.Id).ToList();
        var roleRows = await db.UserRoles
            .Where(ur => ids.Contains(ur.UserId))
            .Join(db.Roles, ur => ur.RoleId, r => r.Id, (ur, r) => new { ur.UserId, r.Name })
            .ToListAsync(ct);
        var rolesByUser = roleRows.GroupBy(x => x.UserId)
            .ToDictionary(g => g.Key, g => (IReadOnlyList<string>)g.Select(x => x.Name!).ToList());

        var roleIds = page.Where(u => u.ChurchRoleId != null).Select(u => u.ChurchRoleId!.Value).Distinct().ToList();
        var roleNames = await db.ChurchRoles.AsNoTracking().Where(r => roleIds.Contains(r.Id)).ToDictionaryAsync(r => r.Id, r => r.Name, ct);

        return new PagedResult<UserDto>
        {
            Items = page.Select(u => ToDto(u, rolesByUser.GetValueOrDefault(u.Id) ?? [], null,
                u.ChurchRoleId is { } rid ? roleNames.GetValueOrDefault(rid) : null)).ToList(),
            Page = query.Page,
            PageSize = query.Take,
            TotalCount = total
        };
    }

    public async Task<UserDto> GetAsync(Guid id, CancellationToken ct)
    {
        var user = await userManager.FindByIdAsync(id.ToString())
                   ?? throw new NotFoundException("User not found.");
        EnsureSameChurch(user);
        var current = await userManager.GetRolesAsync(user);
        var (roleName, permissions) = await ChurchRoleService.ForUserAsync(db, user, current, ct);
        return ToDto(user, current, null, roleName, permissions);
    }

    public async Task<UserDto> CreateAsync(CreateUserRequest request, CancellationToken ct)
    {
        var email = request.Email.Trim();
        if (await userManager.FindByEmailAsync(email) is not null)
            throw new ConflictException("An account with this email already exists.");

        var chosen = await ResolveRoleAsync(request.Role, ct);
        await EnsureCanGrantAsync(chosen, ct);
        // Plain Member accounts are free of the plan's account limit; every other role is a staff account
        if (chosen.Name != Roles.Member) await entitlements.RequireUserRoomAsync(ct);
        var user = new ApplicationUser
        {
            Id = Guid.CreateVersion7(),
            UserName = email,
            Email = email,
            FullName = request.FullName.Trim(),
            IsActive = true,
            CreatedAt = time.GetUtcNow().UtcDateTime,
            TenantId = tenant.Require(),
            ChurchRoleId = chosen.Id
        };

        // Two writes (user + role) must succeed or fail together.
        await using var tx = await db.Database.BeginTransactionAsync(ct);
        Ensure(await userManager.CreateAsync(user, request.Password));
        Ensure(await userManager.AddToRoleAsync(user, chosen.IdentityRole));
        await tx.CommitAsync(ct);
        Audit($"Created the account of {user.FullName} ({chosen.Name})", user);

        return ToDto(user, [chosen.IdentityRole], null, chosen.Name);
    }

    public async Task<UserDto> SetRoleAsync(Guid id, string role, Guid actorId, CancellationToken ct)
    {
        if (id == actorId)
            throw new ForbiddenException("You cannot change your own role.");

        var user = await userManager.FindByIdAsync(id.ToString())
                   ?? throw new NotFoundException("User not found.");
        EnsureSameChurch(user);

        var chosen = await ResolveRoleAsync(role, ct);
        await EnsureCanGrantAsync(chosen, ct);
        var current = await userManager.GetRolesAsync(user);
        EnsureCanActOnUser(current);
        // A member becoming staff takes up one of the plan's accounts
        if (chosen.Name != Roles.Member && await WasMemberAsync(user, current, ct)) await entitlements.RequireUserRoomAsync(ct);
        if (current.Contains(Roles.Admin) && chosen.IdentityRole != Roles.Admin && await CountActiveAdminsAsync(user.TenantId, ct) <= 1)
            throw new ConflictException("The last active administrator cannot be demoted.");

        await using var tx = await db.Database.BeginTransactionAsync(ct);
        if (current.Count > 0)
            Ensure(await userManager.RemoveFromRolesAsync(user, current));
        Ensure(await userManager.AddToRoleAsync(user, chosen.IdentityRole));
        user.ChurchRoleId = chosen.Id;
        Ensure(await userManager.UpdateAsync(user));
        await tx.CommitAsync(ct);
        Audit($"Changed the role of {user.FullName} to {chosen.Name}", user);

        return ToDto(user, [chosen.IdentityRole], null, chosen.Name);
    }

    private async Task<bool> WasMemberAsync(ApplicationUser user, IList<string> identityRoles, CancellationToken ct)
    {
        if (user.ChurchRoleId is { } id)
            return await db.ChurchRoles.AsNoTracking().AnyAsync(r => r.Id == id && r.IsSystem && r.Name == Roles.Member, ct);
        return identityRoles.Contains(Roles.Member);
    }

    public async Task<UserDto> SetActiveAsync(Guid id, bool isActive, Guid actorId, CancellationToken ct)
    {
        if (!isActive && id == actorId)
            throw new ForbiddenException("You cannot deactivate your own account.");

        var user = await userManager.FindByIdAsync(id.ToString())
                   ?? throw new NotFoundException("User not found.");
        EnsureSameChurch(user);
        var roles = await userManager.GetRolesAsync(user);
        EnsureCanActOnUser(roles);

        if (!isActive && roles.Contains(Roles.Admin) && user.IsActive && await CountActiveAdminsAsync(user.TenantId, ct) <= 1)
            throw new ConflictException("The last active administrator cannot be deactivated.");

        user.IsActive = isActive;
        Ensure(await userManager.UpdateAsync(user));
        accountStatus.Forget(user.Id); // takes effect on the very next request, not after the cache expires

        if (!isActive)
        {
            // A deactivated user must not be able to refresh their way back in.
            var now = time.GetUtcNow().UtcDateTime;
            await db.RefreshTokens
                .Where(t => t.UserId == user.Id && t.RevokedAt == null)
                .ExecuteUpdateAsync(s => s.SetProperty(t => t.RevokedAt, now), ct);
        }

        Audit(isActive ? $"Activated the account of {user.FullName}" : $"Deactivated the account of {user.FullName}", user);
        return ToDto(user, roles, null, await RoleNameAsync(user, ct));
    }

    // Account changes are not covered by the automatic data audit (Identity tables), so they are noted here
    private void Audit(string summary, ApplicationUser target) => activity.Write(new ActivityLog
    {
        At = time.GetUtcNow().UtcDateTime,
        TenantId = target.TenantId,
        UserId = http.HttpContext?.User.FindFirst("sub") is { } sub && Guid.TryParse(sub.Value, out var id) ? id : null,
        UserName = http.HttpContext?.User.FindFirst("name")?.Value,
        Category = ActivityCategory.User,
        Level = ActivityLevel.Info,
        Summary = summary,
        TraceId = http.HttpContext?.TraceIdentifier,
        Details = $"Account id: {target.Id}"
    });

    // AspNetUsers is not auto-filtered by AppDbContext, so always scope the count to this church.
    private Task<int> CountActiveAdminsAsync(Guid? tenantId, CancellationToken ct) =>
        (from u in db.Users
         join ur in db.UserRoles on u.Id equals ur.UserId
         join r in db.Roles on ur.RoleId equals r.Id
         where u.TenantId == tenantId && r.Name == Roles.Admin && u.IsActive
         select u.Id).CountAsync(ct);

    private static void Ensure(IdentityResult result)
    {
        if (!result.Succeeded)
            throw new BadRequestException(string.Join(" ", result.Errors.Select(e => e.Description)));
    }

    public static UserDto ToDto(ApplicationUser u, IEnumerable<string> roles, Guid? roleId = null, string? roleName = null, IReadOnlyList<string>? permissions = null)
    {
        var roleList = roles.ToList();
        return new UserDto
        {
            Id = u.Id,
            FullName = u.FullName,
            Email = u.Email ?? string.Empty,
            IsActive = u.IsActive,
            Roles = roleList,
            RoleId = roleId ?? u.ChurchRoleId,
            RoleName = roleName,
            Permissions = permissions ?? [],
            CreatedAt = u.CreatedAt,
            HasPin = u.PinHash is not null,
            MustSetPin = PinRules.MustSetPin(roleList, permissions)
        };
    }
}
