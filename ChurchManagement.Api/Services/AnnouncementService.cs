using ChurchManagement.Api.Data;
using ChurchManagement.Api.Dtos;
using ChurchManagement.Api.Extensions;
using ChurchManagement.Api.Helpers;
using ChurchManagement.Api.Models;
using ChurchManagement.Api.Models.Entities;
using Microsoft.EntityFrameworkCore;

namespace ChurchManagement.Api.Services;

public interface IAnnouncementService
{
    // includeExpired is only honoured when canManage is true
    Task<PagedResult<AnnouncementDto>> ListAsync(AnnouncementListQuery query, bool canManage, CancellationToken ct);
    Task<AnnouncementDto> GetAsync(Guid id, bool canManage, CancellationToken ct);
    Task<AnnouncementDto> CreateAsync(CreateAnnouncementRequest request, CancellationToken ct);
    Task<AnnouncementDto> UpdateAsync(Guid id, UpdateAnnouncementRequest request, CancellationToken ct);
    Task DeleteAsync(Guid id, CancellationToken ct);
}

public class AnnouncementService(AppDbContext db, IUserNameLookup names, TimeProvider time, INotificationPublisher bell, ICurrentUser currentUser) : IAnnouncementService
{
    private DateOnly Today => DateOnly.FromDateTime(time.GetUtcNow().UtcDateTime);

    public async Task<PagedResult<AnnouncementDto>> ListAsync(AnnouncementListQuery query, bool canManage, CancellationToken ct)
    {
        var today = Today;
        var q = db.Announcements.AsNoTracking();
        if (!(canManage && query.IncludeExpired))
            q = q.Where(a => a.ExpiresOn == null || a.ExpiresOn >= today);

        var total = await q.CountAsync(ct);
        var rows = await q.OrderByDescending(a => a.IsPinned).ThenByDescending(a => a.CreatedAt).ThenBy(a => a.Id)
            .Skip(query.Skip).Take(query.Take)
            .ToListAsync(ct);

        var lookup = await names.GetNamesAsync(rows.SelectMany(a => new[] { a.CreatedBy, a.UpdatedBy }), ct);
        return new PagedResult<AnnouncementDto>
        {
            Items = rows.Select(a => ToDto(a, lookup, today)).ToList(),
            Page = query.Page,
            PageSize = query.Take,
            TotalCount = total
        };
    }

    public async Task<AnnouncementDto> GetAsync(Guid id, bool canManage, CancellationToken ct)
    {
        var today = Today;
        var a = await db.Announcements.AsNoTracking().FirstOrDefaultAsync(x => x.Id == id, ct)
                ?? throw new NotFoundException("Announcement not found.");
        // An expired notice is gone as far as a member is concerned
        if (!canManage && a.ExpiresOn is { } last && last < today)
            throw new NotFoundException("Announcement not found.");

        var lookup = await names.GetNamesAsync([a.CreatedBy, a.UpdatedBy], ct);
        return ToDto(a, lookup, today);
    }

    public async Task<AnnouncementDto> CreateAsync(CreateAnnouncementRequest r, CancellationToken ct)
    {
        var a = new Announcement();
        Apply(a, r);
        db.Announcements.Add(a);
        await db.SaveChangesAsync(ct);

        // Everyone but the author gets it in their bell (only on creation, so edits do not nag)
        await bell.NotifyEveryoneAsync(NotificationType.Announcement, a.Title, a.Body, "/", currentUser.UserId, ct);
        return await GetAsync(a.Id, canManage: true, ct);
    }

    public async Task<AnnouncementDto> UpdateAsync(Guid id, UpdateAnnouncementRequest r, CancellationToken ct)
    {
        var a = await db.Announcements.FirstOrDefaultAsync(x => x.Id == id, ct)
                ?? throw new NotFoundException("Announcement not found.");
        db.SetClientRowVersion(a, r.RowVersion);
        Apply(a, r);
        await db.SaveChangesAsync(ct);
        return await GetAsync(id, canManage: true, ct);
    }

    public async Task DeleteAsync(Guid id, CancellationToken ct)
    {
        var a = await db.Announcements.FirstOrDefaultAsync(x => x.Id == id, ct)
                ?? throw new NotFoundException("Announcement not found.");
        db.Announcements.Remove(a); // soft delete
        await db.SaveChangesAsync(ct);
    }

    private void Apply(Announcement a, AnnouncementWriteModel r)
    {
        if (r.ExpiresOn is { } last && last < Today)
            throw new BadRequestException("The last day to show it cannot be in the past.");

        a.Title = r.Title.Trim();
        a.Body = r.Body.Trim();
        a.IsPinned = r.IsPinned;
        a.ExpiresOn = r.ExpiresOn;
    }

    private static AnnouncementDto ToDto(Announcement a, IReadOnlyDictionary<Guid, string> names, DateOnly today) => new()
    {
        Id = a.Id,
        Title = a.Title,
        Body = a.Body,
        IsPinned = a.IsPinned,
        ExpiresOn = a.ExpiresOn,
        IsExpired = a.ExpiresOn is { } last && last < today,
        RowVersion = a.RowVersion.ToRowVersionString(),
        Audit = new AuditDto
        {
            CreatedAt = a.CreatedAt,
            CreatedByName = a.CreatedBy is { } c && names.TryGetValue(c, out var cn) ? cn : null,
            UpdatedAt = a.UpdatedAt,
            UpdatedByName = a.UpdatedBy is { } u && names.TryGetValue(u, out var un) ? un : null
        }
    };
}
