using ChurchManagement.Api.Helpers;
using ChurchManagement.Api.Data;
using ChurchManagement.Api.Models;
using ChurchManagement.Api.Models.Entities;
using ChurchManagement.Api.Dtos;
using ChurchManagement.Api.Extensions;
using Microsoft.EntityFrameworkCore;

namespace ChurchManagement.Api.Services;

public interface IGatheringService
{
    Task<PagedResult<GatheringDto>> ListAsync(GatheringListQuery query, CancellationToken ct);
    Task<GatheringDto> GetAsync(Guid id, CancellationToken ct);
    Task<GatheringDto> CreateAsync(CreateGatheringRequest request, CancellationToken ct);
    Task<GatheringDto> UpdateAsync(Guid id, UpdateGatheringRequest request, CancellationToken ct);
    Task DeleteAsync(Guid id, CancellationToken ct);

    Task<PagedResult<AttendeeDto>> ListAttendanceAsync(Guid id, PagedQuery query, CancellationToken ct);
    Task<AttendanceResultDto> SetAttendanceAsync(Guid id, SetAttendanceRequest request, CancellationToken ct);
    Task<PagedResult<MyAttendanceDto>> MineAsync(Guid userId, PagedQuery query, CancellationToken ct);
}

public class GatheringService(AppDbContext db, TimeProvider time, IUserNameLookup names) : IGatheringService
{
    private DateOnly Today => DateOnly.FromDateTime(time.GetUtcNow().UtcDateTime);

    public async Task<PagedResult<GatheringDto>> ListAsync(GatheringListQuery query, CancellationToken ct)
    {
        if (query.From > query.To)
            throw new BadRequestException("'from' cannot be after 'to'.");

        var q = db.Gatherings.AsNoTracking();
        if (query.From is { } from) q = q.Where(g => g.Date >= from);
        if (query.To is { } to) q = q.Where(g => g.Date <= to);
        if (query.Type is { } type) q = q.Where(g => g.Type == type);

        var total = await q.CountAsync(ct);
        var rows = await q.OrderByDescending(g => g.Date).ThenByDescending(g => g.StartTime).ThenBy(g => g.Id)
            .Skip(query.Skip).Take(query.Take)
            .Select(g => new { Gathering = g, Count = g.Attendance.Count })
            .ToListAsync(ct);

        var lookup = await names.GetNamesAsync(rows.SelectMany(r => new[] { r.Gathering.CreatedBy, r.Gathering.UpdatedBy }), ct);
        return new PagedResult<GatheringDto>
        {
            Items = rows.Select(r => ToDto(r.Gathering, r.Count, lookup)).ToList(),
            Page = query.Page,
            PageSize = query.Take,
            TotalCount = total
        };
    }

    public async Task<GatheringDto> GetAsync(Guid id, CancellationToken ct)
    {
        var g = await db.Gatherings.AsNoTracking().FirstOrDefaultAsync(x => x.Id == id, ct)
                ?? throw new NotFoundException("Gathering not found.");
        var count = await db.AttendanceRecords.CountAsync(a => a.GatheringId == id, ct);
        var lookup = await names.GetNamesAsync([g.CreatedBy, g.UpdatedBy], ct);
        return ToDto(g, count, lookup);
    }

    public async Task<GatheringDto> CreateAsync(CreateGatheringRequest r, CancellationToken ct)
    {
        await EnsureUniqueAsync(r, null, ct);
        var g = new Gathering();
        Apply(g, r);
        db.Gatherings.Add(g);
        await db.SaveChangesAsync(ct);
        return await GetAsync(g.Id, ct);
    }

    public async Task<GatheringDto> UpdateAsync(Guid id, UpdateGatheringRequest r, CancellationToken ct)
    {
        var g = await db.Gatherings.FirstOrDefaultAsync(x => x.Id == id, ct)
                ?? throw new NotFoundException("Gathering not found.");
        db.SetClientRowVersion(g, r.RowVersion);
        await EnsureUniqueAsync(r, id, ct);
        Apply(g, r);
        await db.SaveChangesAsync(ct);
        return await GetAsync(id, ct);
    }

    public async Task DeleteAsync(Guid id, CancellationToken ct)
    {
        var g = await db.Gatherings.FirstOrDefaultAsync(x => x.Id == id, ct)
                ?? throw new NotFoundException("Gathering not found.");

        // The attendance of a deleted gathering is hidden with it, in one transaction.
        await using var tx = await db.Database.BeginTransactionAsync(ct);
        var records = await db.AttendanceRecords.Where(a => a.GatheringId == id).ToListAsync(ct);
        db.AttendanceRecords.RemoveRange(records);
        db.Gatherings.Remove(g);
        await db.SaveChangesAsync(ct);
        await tx.CommitAsync(ct);
    }

    public async Task<PagedResult<AttendeeDto>> ListAttendanceAsync(Guid id, PagedQuery query, CancellationToken ct)
    {
        if (!await db.Gatherings.AnyAsync(g => g.Id == id, ct))
            throw new NotFoundException("Gathering not found.");

        var q = db.AttendanceRecords.AsNoTracking().Include(a => a.Member).Where(a => a.GatheringId == id);
        var total = await q.CountAsync(ct);
        var page = await q.OrderBy(a => a.Member.LastName).ThenBy(a => a.Member.FirstName).ThenBy(a => a.Id)
            .Skip(query.Skip).Take(query.Take).ToListAsync(ct);

        return new PagedResult<AttendeeDto>
        {
            Items = page.Select(a => new AttendeeDto { MemberId = a.MemberId, FullName = a.Member.FullName, MarkedAt = a.CreatedAt }).ToList(),
            Page = query.Page,
            PageSize = query.Take,
            TotalCount = total
        };
    }

    // Replace-style and idempotent: sending the same list twice changes nothing the second time.
    // The gathering's rowVersion is checked, so two people taking attendance at once cannot silently overwrite each other.
    public async Task<AttendanceResultDto> SetAttendanceAsync(Guid id, SetAttendanceRequest r, CancellationToken ct)
    {
        var g = await db.Gatherings.FirstOrDefaultAsync(x => x.Id == id, ct)
                ?? throw new NotFoundException("Gathering not found.");

        if (g.Date > Today)
            throw new BadRequestException("Attendance cannot be recorded for a gathering in the future.");

        db.SetClientRowVersion(g, r.RowVersion);

        var wanted = r.MemberIds.Distinct().ToList();
        var valid = await db.Members.Where(m => wanted.Contains(m.Id)).Select(m => m.Id).ToListAsync(ct);
        if (valid.Count != wanted.Count)
            throw new BadRequestException($"{wanted.Count - valid.Count} member id(s) do not exist or are archived.");

        await using var tx = await db.Database.BeginTransactionAsync(ct);

        var existing = await db.AttendanceRecords.Where(a => a.GatheringId == id).ToListAsync(ct);
        var wantedSet = wanted.ToHashSet();
        var existingSet = existing.Select(a => a.MemberId).ToHashSet();

        var toRemove = existing.Where(a => !wantedSet.Contains(a.MemberId)).ToList();
        var toAdd = wanted.Where(m => !existingSet.Contains(m)).ToList();

        db.AttendanceRecords.RemoveRange(toRemove); // soft deletes
        db.AttendanceRecords.AddRange(toAdd.Select(m => new AttendanceRecord { GatheringId = id, MemberId = m }));

        if (r.VisitorCount is { } visitors) g.VisitorCount = visitors;
        // Always touch the gathering so its rowVersion moves on every attendance save.
        db.Entry(g).Property(x => x.VisitorCount).IsModified = true;

        await db.SaveChangesAsync(ct);
        await tx.CommitAsync(ct);

        return new AttendanceResultDto
        {
            MemberAttendanceCount = wanted.Count,
            VisitorCount = g.VisitorCount,
            Added = toAdd.Count,
            Removed = toRemove.Count,
            RowVersion = g.RowVersion.ToRowVersionString()
        };
    }

    public async Task<PagedResult<MyAttendanceDto>> MineAsync(Guid userId, PagedQuery query, CancellationToken ct)
    {
        var memberId = await db.Members.Where(m => m.UserId == userId).Select(m => (Guid?)m.Id).FirstOrDefaultAsync(ct);
        if (memberId is null)
            return new PagedResult<MyAttendanceDto> { Page = query.Page, PageSize = query.Take };

        var q = db.AttendanceRecords.AsNoTracking().Where(a => a.MemberId == memberId);
        var total = await q.CountAsync(ct);
        var page = await q.OrderByDescending(a => a.Gathering.Date).ThenBy(a => a.Id)
            .Skip(query.Skip).Take(query.Take)
            .Select(a => new MyAttendanceDto
            {
                GatheringId = a.GatheringId,
                Title = a.Gathering.Title,
                Type = a.Gathering.Type,
                Date = a.Gathering.Date
            })
            .ToListAsync(ct);

        return new PagedResult<MyAttendanceDto> { Items = page, Page = query.Page, PageSize = query.Take, TotalCount = total };
    }

    private async Task EnsureUniqueAsync(GatheringWriteModel r, Guid? selfId, CancellationToken ct)
    {
        var title = r.Title.Trim();
        var date = r.Date ?? throw new BadRequestException("Date is required.");
        var type = r.Type ?? throw new BadRequestException("Type is required.");
        if (await db.Gatherings.AnyAsync(g => g.Date == date && g.Type == type && g.Title == title && g.Id != selfId, ct))
            throw new ConflictException("A gathering with the same title, type and date already exists.");
    }

    private static void Apply(Gathering g, GatheringWriteModel r)
    {
        g.Title = r.Title.Trim();
        g.Type = r.Type ?? throw new BadRequestException("Type is required.");
        g.Date = r.Date ?? throw new BadRequestException("Date is required.");
        g.StartTime = r.StartTime;
        g.Location = string.IsNullOrWhiteSpace(r.Location) ? null : r.Location.Trim();
        g.Notes = string.IsNullOrWhiteSpace(r.Notes) ? null : r.Notes.Trim();
    }

    private static GatheringDto ToDto(Gathering g, int count, IReadOnlyDictionary<Guid, string> names) => new()
    {
        Id = g.Id,
        Title = g.Title,
        Type = g.Type,
        Date = g.Date,
        StartTime = g.StartTime,
        Location = g.Location,
        Notes = g.Notes,
        MemberAttendanceCount = count,
        VisitorCount = g.VisitorCount,
        RowVersion = g.RowVersion.ToRowVersionString(),
        Audit = new AuditDto
        {
            CreatedAt = g.CreatedAt,
            CreatedByName = g.CreatedBy is { } c && names.TryGetValue(c, out var cn) ? cn : null,
            UpdatedAt = g.UpdatedAt,
            UpdatedByName = g.UpdatedBy is { } u && names.TryGetValue(u, out var un) ? un : null
        }
    };
}
