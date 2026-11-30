using ChurchManagement.Api.Helpers;
using ChurchManagement.Api.Data;
using ChurchManagement.Api.Models;
using ChurchManagement.Api.Models.Entities;
using ChurchManagement.Api.Dtos;
using ChurchManagement.Api.Extensions;
using Microsoft.EntityFrameworkCore;

namespace ChurchManagement.Api.Services;

public interface IMinistryService
{
    Task<PagedResult<MinistryDto>> ListAsync(MinistryListQuery query, CancellationToken ct);
    Task<MinistryDto> GetAsync(Guid id, CancellationToken ct);
    Task<MinistryDto> CreateAsync(CreateMinistryRequest request, CancellationToken ct);
    Task<MinistryDto> UpdateAsync(Guid id, UpdateMinistryRequest request, CancellationToken ct);
    Task DeleteAsync(Guid id, CancellationToken ct);

    Task<PagedResult<MinistryMemberDto>> ListMembersAsync(Guid ministryId, MinistryRosterQuery query, CancellationToken ct);
    Task<MinistryMemberDto> AddMemberAsync(Guid ministryId, AddMinistryMemberRequest request, bool callerIsStaff, CancellationToken ct);
    Task<MinistryMemberDto> ChangeRoleAsync(Guid ministryId, Guid memberId, ChangeMinistryRoleRequest request, bool callerIsStaff, CancellationToken ct);
    Task RemoveMemberAsync(Guid ministryId, Guid memberId, bool callerIsStaff, CancellationToken ct);

    Task<IReadOnlyList<MyMinistryDto>> MineAsync(Guid userId, CancellationToken ct);
}

public class MinistryService(AppDbContext db, TimeProvider time, IUserNameLookup names, ICurrentUser currentUser, INotificationPublisher bell) : IMinistryService
{
    private bool CallerIsStaff => currentUser.IsInRole(Roles.Admin) || currentUser.IsInRole(Roles.Pastor);

    // Ministries are open to see. A special group is only seen by its current members, and by Admin and Pastor.
    private IQueryable<Ministry> Visible(IQueryable<Ministry> q)
    {
        if (CallerIsStaff) return q;
        var userId = currentUser.UserId;
        return q.Where(m => m.Kind == MinistryKind.Ministry
                            || m.Members.Any(x => x.LeftOn == null && x.Member.UserId == userId));
    }

    private DateOnly Today => DateOnly.FromDateTime(time.GetUtcNow().UtcDateTime);

    public async Task<PagedResult<MinistryDto>> ListAsync(MinistryListQuery query, CancellationToken ct)
    {
        var q = Visible(db.Ministries.AsNoTracking());
        if (query.Kind is { } kind) q = q.Where(m => m.Kind == kind);
        if (!string.IsNullOrWhiteSpace(query.Search))
        {
            var t = query.Search.Trim();
            q = q.Where(m => m.Name.Contains(t));
        }
        if (query.IsActive is { } active) q = q.Where(m => m.IsActive == active);

        var total = await q.CountAsync(ct);
        var rows = await q.OrderBy(m => m.Name).ThenBy(m => m.Id)
            .Skip(query.Skip).Take(query.Take)
            .Select(m => new { Ministry = m, Count = m.Members.Count(x => x.LeftOn == null) })
            .ToListAsync(ct);

        var leaders = await LeadersAsync(rows.Select(r => r.Ministry.Id).ToList(), ct);
        var lookup = await names.GetNamesAsync(rows.SelectMany(r => new[] { r.Ministry.CreatedBy, r.Ministry.UpdatedBy }), ct);

        return new PagedResult<MinistryDto>
        {
            Items = rows.Select(r => ToDto(r.Ministry, r.Count,
                leaders.GetValueOrDefault(r.Ministry.Id) ?? [], lookup)).ToList(),
            Page = query.Page,
            PageSize = query.Take,
            TotalCount = total
        };
    }

    public async Task<MinistryDto> GetAsync(Guid id, CancellationToken ct)
    {
        var m = await Visible(db.Ministries.AsNoTracking()).FirstOrDefaultAsync(x => x.Id == id, ct)
                ?? throw new NotFoundException("Ministry not found.");
        var count = await db.MinistryMembers.CountAsync(x => x.MinistryId == id && x.LeftOn == null, ct);
        var leaders = await LeadersAsync([id], ct);
        var lookup = await names.GetNamesAsync([m.CreatedBy, m.UpdatedBy], ct);
        return ToDto(m, count, leaders.GetValueOrDefault(id) ?? [], lookup);
    }

    public async Task<MinistryDto> CreateAsync(CreateMinistryRequest r, CancellationToken ct)
    {
        await EnsureNameFreeAsync(r.Name, null, ct);
        var m = new Ministry();
        Apply(m, r);
        db.Ministries.Add(m);
        await db.SaveChangesAsync(ct);
        return await GetAsync(m.Id, ct);
    }

    public async Task<MinistryDto> UpdateAsync(Guid id, UpdateMinistryRequest r, CancellationToken ct)
    {
        var m = await db.Ministries.FirstOrDefaultAsync(x => x.Id == id, ct)
                ?? throw new NotFoundException("Ministry not found.");
        db.SetClientRowVersion(m, r.RowVersion);
        await EnsureNameFreeAsync(r.Name, id, ct);
        Apply(m, r);
        await db.SaveChangesAsync(ct);
        return await GetAsync(id, ct);
    }

    public async Task DeleteAsync(Guid id, CancellationToken ct)
    {
        var m = await db.Ministries.FirstOrDefaultAsync(x => x.Id == id, ct)
                ?? throw new NotFoundException("Ministry not found.");
        if (await db.MinistryMembers.AnyAsync(x => x.MinistryId == id && x.LeftOn == null, ct))
            throw new ConflictException("This ministry still has active members. Remove them first.");

        db.Ministries.Remove(m); // soft delete
        await db.SaveChangesAsync(ct);
    }

    public async Task<PagedResult<MinistryMemberDto>> ListMembersAsync(Guid ministryId, MinistryRosterQuery query, CancellationToken ct)
    {
        if (!await Visible(db.Ministries).AnyAsync(m => m.Id == ministryId, ct))
            throw new NotFoundException("Ministry not found.");

        var q = db.MinistryMembers.AsNoTracking().Include(x => x.Member).Where(x => x.MinistryId == ministryId);
        if (!query.IncludeFormer) q = q.Where(x => x.LeftOn == null);

        var total = await q.CountAsync(ct);
        var page = await q.OrderBy(x => x.Member.LastName).ThenBy(x => x.Member.FirstName).ThenBy(x => x.Id)
            .Skip(query.Skip).Take(query.Take).ToListAsync(ct);

        return new PagedResult<MinistryMemberDto>
        {
            Items = page.Select(ToDto).ToList(),
            Page = query.Page,
            PageSize = query.Take,
            TotalCount = total
        };
    }

    public async Task<MinistryMemberDto> AddMemberAsync(Guid ministryId, AddMinistryMemberRequest r, bool callerIsStaff, CancellationToken ct)
    {
        var ministry = await db.Ministries.AsNoTracking().FirstOrDefaultAsync(m => m.Id == ministryId, ct)
                       ?? throw new NotFoundException("Ministry not found.");
        if (!ministry.IsActive)
            throw new ConflictException(ministry.Kind == MinistryKind.SpecialGroup ? "This group is completed." : "This ministry is not active.");

        var role = r.Role ?? throw new BadRequestException("Role is required.");
        EnsureMayTouchLeaderRole(role, callerIsStaff);

        var member = await db.Members.FirstOrDefaultAsync(m => m.Id == r.MemberId, ct)
                     ?? throw new BadRequestException("The member does not exist.");
        if (member.MembershipStatus != MembershipStatus.Active)
            throw new BadRequestException("Only active members can join a ministry.");

        if (await db.MinistryMembers.AnyAsync(x => x.MinistryId == ministryId && x.MemberId == member.Id && x.LeftOn == null, ct))
            throw new ConflictException("This member is already in the ministry.");

        var mm = new MinistryMember { MinistryId = ministryId, MemberId = member.Id, Role = role, JoinedOn = Today, Member = member };
        db.MinistryMembers.Add(mm);
        await db.SaveChangesAsync(ct);

        // A special group is invisible until you are in it, so tell the person when they are added
        if (ministry.Kind == MinistryKind.SpecialGroup && member.UserId is { } user)
            await bell.NotifyUserAsync(user, NotificationType.Group, "Added to a group",
                $"You have been added to {ministry.Name} as {role}.", $"/ministries/{ministryId}", ct);
        return ToDto(mm);
    }

    public async Task<MinistryMemberDto> ChangeRoleAsync(Guid ministryId, Guid memberId, ChangeMinistryRoleRequest r, bool callerIsStaff, CancellationToken ct)
    {
        var mm = await FindActiveAsync(ministryId, memberId, track: true, ct);
        var role = r.Role ?? throw new BadRequestException("Role is required.");

        EnsureMayTouchLeaderRole(role, callerIsStaff);
        EnsureMayTouchLeaderRole(mm.Role, callerIsStaff); // demoting a leader is also staff-only

        db.SetClientRowVersion(mm, r.RowVersion);
        mm.Role = role;
        await db.SaveChangesAsync(ct);
        return ToDto(mm);
    }

    public async Task RemoveMemberAsync(Guid ministryId, Guid memberId, bool callerIsStaff, CancellationToken ct)
    {
        var mm = await FindActiveAsync(ministryId, memberId, track: true, ct);
        EnsureMayTouchLeaderRole(mm.Role, callerIsStaff);

        mm.LeftOn = Today; // keep the history
        await db.SaveChangesAsync(ct);
    }

    public async Task<IReadOnlyList<MyMinistryDto>> MineAsync(Guid userId, CancellationToken ct)
    {
        var memberId = await db.Members.Where(m => m.UserId == userId).Select(m => (Guid?)m.Id).FirstOrDefaultAsync(ct);
        if (memberId is null) return [];

        return await db.MinistryMembers.AsNoTracking()
            .Where(x => x.MemberId == memberId && x.LeftOn == null)
            .OrderBy(x => x.Ministry.Name)
            .Select(x => new MyMinistryDto
            {
                MinistryId = x.MinistryId,
                MinistryName = x.Ministry.Name,
                Kind = x.Ministry.Kind,
                Role = x.Role,
                JoinedOn = x.JoinedOn
            })
            .ToListAsync(ct);
    }

    // Only pastors/admins may create, change or remove Leaders; a leader cannot appoint or remove leaders
    private static void EnsureMayTouchLeaderRole(MinistryRole role, bool callerIsStaff)
    {
        if (role == MinistryRole.Leader && !callerIsStaff)
            throw new ForbiddenException("Only a pastor or an admin can appoint, change or remove a ministry leader.");
    }

    private async Task<MinistryMember> FindActiveAsync(Guid ministryId, Guid memberId, bool track, CancellationToken ct)
    {
        var q = db.MinistryMembers.Include(x => x.Member).AsQueryable();
        if (!track) q = q.AsNoTracking();
        return await q.FirstOrDefaultAsync(x => x.MinistryId == ministryId && x.MemberId == memberId && x.LeftOn == null, ct)
               ?? throw new NotFoundException("That member is not an active member of this ministry.");
    }

    private async Task<Dictionary<Guid, IReadOnlyList<MemberLookupDto>>> LeadersAsync(List<Guid> ministryIds, CancellationToken ct)
    {
        var rows = await db.MinistryMembers.AsNoTracking()
            .Where(x => ministryIds.Contains(x.MinistryId) && x.Role == MinistryRole.Leader && x.LeftOn == null)
            .Select(x => new { x.MinistryId, x.MemberId, x.Member.FirstName, x.Member.OtherNames, x.Member.LastName })
            .ToListAsync(ct);

        return rows.GroupBy(r => r.MinistryId).ToDictionary(
            g => g.Key,
            g => (IReadOnlyList<MemberLookupDto>)g.Select(r => new MemberLookupDto
            {
                Id = r.MemberId,
                FullName = Member.BuildFullName(r.FirstName, r.OtherNames, r.LastName)
            }).ToList());
    }

    private async Task EnsureNameFreeAsync(string name, Guid? selfId, CancellationToken ct)
    {
        var n = name.Trim();
        if (await db.Ministries.AnyAsync(m => m.Name == n && m.Id != selfId, ct))
            throw new ConflictException("A ministry with this name already exists.");
    }

    private static void Apply(Ministry m, MinistryWriteModel r)
    {
        m.Name = r.Name.Trim();
        m.Description = string.IsNullOrWhiteSpace(r.Description) ? null : r.Description.Trim();
        m.IsActive = r.IsActive;
        m.Kind = r.Kind;
        m.EndsOn = r.Kind == MinistryKind.SpecialGroup ? r.EndsOn : null;
    }

    private static MinistryDto ToDto(Ministry m, int count, IReadOnlyList<MemberLookupDto> leaders,
        IReadOnlyDictionary<Guid, string> names) => new()
    {
        Id = m.Id,
        Name = m.Name,
        Description = m.Description,
        IsActive = m.IsActive,
        Kind = m.Kind,
        EndsOn = m.EndsOn,
        ActiveMemberCount = count,
        Leaders = leaders,
        RowVersion = m.RowVersion.ToRowVersionString(),
        Audit = new AuditDto
        {
            CreatedAt = m.CreatedAt,
            CreatedByName = m.CreatedBy is { } c && names.TryGetValue(c, out var cn) ? cn : null,
            UpdatedAt = m.UpdatedAt,
            UpdatedByName = m.UpdatedBy is { } u && names.TryGetValue(u, out var un) ? un : null
        }
    };

    private static MinistryMemberDto ToDto(MinistryMember x) => new()
    {
        MemberId = x.MemberId,
        FullName = x.Member.FullName,
        Phone = x.Member.Phone,
        Role = x.Role,
        JoinedOn = x.JoinedOn,
        LeftOn = x.LeftOn,
        RowVersion = x.RowVersion.ToRowVersionString()
    };
}
