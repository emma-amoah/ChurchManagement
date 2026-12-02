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

    // The church's own copy of a built-in role (null until the church's roles have been set up)
    private Task<Guid?> SystemRoleIdAsync(string role, CancellationToken ct) =>
        db.ChurchRoles.AsNoTracking().Where(r => r.IsSystem && r.Name == role).Select(r => (Guid?)r.Id).FirstOrDefaultAsync(ct);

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
            users = users.Where(u => db.UserRoles.Any(ur =>
                ur.UserId == u.Id && db.Roles.Any(r => r.Id == ur.RoleId && r.Name == role)));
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

        return new PagedResult<UserDto>
        {
            Items = page.Select(u => ToDto(u, rolesByUser.GetValueOrDefault(u.Id) ?? [])).ToList(),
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
        return ToDto(user, await userManager.GetRolesAsync(user));
    }

    public async Task<UserDto> CreateAsync(CreateUserRequest request, CancellationToken ct)
    {
        await entitlements.RequireUserRoomAsync(ct);
        var email = request.Email.Trim();
        if (await userManager.FindByEmailAsync(email) is not null)
            throw new ConflictException("An account with this email already exists.");

        var user = new ApplicationUser
        {
            Id = Guid.CreateVersion7(),
            UserName = email,
            Email = email,
            FullName = request.FullName.Trim(),
            IsActive = true,
            CreatedAt = time.GetUtcNow().UtcDateTime,
            TenantId = tenant.Require(),
            ChurchRoleId = await SystemRoleIdAsync(request.Role, ct)
        };

        // Two writes (user + role) must succeed or fail together.
        await using var tx = await db.Database.BeginTransactionAsync(ct);
        Ensure(await userManager.CreateAsync(user, request.Password));
        Ensure(await userManager.AddToRoleAsync(user, request.Role));
        await tx.CommitAsync(ct);
        Audit($"Created the account of {user.FullName} ({request.Role})", user);

        return ToDto(user, [request.Role]);
    }

    public async Task<UserDto> SetRoleAsync(Guid id, string role, Guid actorId, CancellationToken ct)
    {
        if (id == actorId)
            throw new ForbiddenException("You cannot change your own role.");

        var user = await userManager.FindByIdAsync(id.ToString())
                   ?? throw new NotFoundException("User not found.");
        EnsureSameChurch(user);

        var current = await userManager.GetRolesAsync(user);
        if (current.Contains(Roles.Admin) && role != Roles.Admin && await CountActiveAdminsAsync(ct) <= 1)
            throw new ConflictException("The last active administrator cannot be demoted.");

        await using var tx = await db.Database.BeginTransactionAsync(ct);
        if (current.Count > 0)
            Ensure(await userManager.RemoveFromRolesAsync(user, current));
        Ensure(await userManager.AddToRoleAsync(user, role));
        user.ChurchRoleId = await SystemRoleIdAsync(role, ct);
        Ensure(await userManager.UpdateAsync(user));
        await tx.CommitAsync(ct);
        Audit($"Changed the role of {user.FullName} to {role}", user);

        return ToDto(user, [role]);
    }

    public async Task<UserDto> SetActiveAsync(Guid id, bool isActive, Guid actorId, CancellationToken ct)
    {
        if (!isActive && id == actorId)
            throw new ForbiddenException("You cannot deactivate your own account.");

        var user = await userManager.FindByIdAsync(id.ToString())
                   ?? throw new NotFoundException("User not found.");
        EnsureSameChurch(user);
        var roles = await userManager.GetRolesAsync(user);

        if (!isActive && roles.Contains(Roles.Admin) && user.IsActive && await CountActiveAdminsAsync(ct) <= 1)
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
        return ToDto(user, roles);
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

    private Task<int> CountActiveAdminsAsync(CancellationToken ct) =>
        (from u in db.Users
         join ur in db.UserRoles on u.Id equals ur.UserId
         join r in db.Roles on ur.RoleId equals r.Id
         where r.Name == Roles.Admin && u.IsActive
         select u.Id).CountAsync(ct);

    private static void Ensure(IdentityResult result)
    {
        if (!result.Succeeded)
            throw new BadRequestException(string.Join(" ", result.Errors.Select(e => e.Description)));
    }

    public static UserDto ToDto(ApplicationUser u, IEnumerable<string> roles)
    {
        var roleList = roles.ToList();
        return new UserDto
        {
            Id = u.Id,
            FullName = u.FullName,
            Email = u.Email ?? string.Empty,
            IsActive = u.IsActive,
            Roles = roleList,
            CreatedAt = u.CreatedAt,
            HasPin = u.PinHash is not null,
            MustSetPin = PinRules.MustSetPin(roleList)
        };
    }
}
