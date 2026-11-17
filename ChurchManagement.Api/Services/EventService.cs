using ChurchManagement.Api.Data;
using ChurchManagement.Api.Dtos;
using ChurchManagement.Api.Extensions;
using ChurchManagement.Api.Helpers;
using ChurchManagement.Api.Models.Entities;
using Microsoft.EntityFrameworkCore;

namespace ChurchManagement.Api.Services;

public interface IEventService
{
    Task<PagedResult<EventDto>> ListAsync(EventListQuery query, CancellationToken ct);
    Task<EventDto> GetAsync(Guid id, CancellationToken ct);
    Task<EventDto> CreateAsync(CreateEventRequest request, CancellationToken ct);
    Task<EventDto> UpdateAsync(Guid id, UpdateEventRequest request, CancellationToken ct);
    Task DeleteAsync(Guid id, CancellationToken ct);
}

public class EventService(AppDbContext db, IUserNameLookup names) : IEventService
{
    public async Task<PagedResult<EventDto>> ListAsync(EventListQuery query, CancellationToken ct)
    {
        if (query.From > query.To)
            throw new BadRequestException("'from' cannot be after 'to'.");

        var q = db.Events.AsNoTracking();
        if (query.From is { } from) q = q.Where(e => e.Date >= from);
        if (query.To is { } to) q = q.Where(e => e.Date <= to);

        var total = await q.CountAsync(ct);
        var rows = await q.OrderBy(e => e.Date).ThenBy(e => e.Title).ThenBy(e => e.Id)
            .Skip(query.Skip).Take(query.Take)
            .ToListAsync(ct);

        var lookup = await names.GetNamesAsync(rows.SelectMany(e => new[] { e.CreatedBy, e.UpdatedBy }), ct);
        return new PagedResult<EventDto>
        {
            Items = rows.Select(e => ToDto(e, lookup)).ToList(),
            Page = query.Page,
            PageSize = query.Take,
            TotalCount = total
        };
    }

    public async Task<EventDto> GetAsync(Guid id, CancellationToken ct)
    {
        var e = await db.Events.AsNoTracking().FirstOrDefaultAsync(x => x.Id == id, ct)
                ?? throw new NotFoundException("Event not found.");
        var lookup = await names.GetNamesAsync([e.CreatedBy, e.UpdatedBy], ct);
        return ToDto(e, lookup);
    }

    public async Task<EventDto> CreateAsync(CreateEventRequest r, CancellationToken ct)
    {
        var e = new ChurchEvent();
        Apply(e, r);
        db.Events.Add(e);
        await db.SaveChangesAsync(ct);
        return await GetAsync(e.Id, ct);
    }

    public async Task<EventDto> UpdateAsync(Guid id, UpdateEventRequest r, CancellationToken ct)
    {
        var e = await db.Events.FirstOrDefaultAsync(x => x.Id == id, ct)
                ?? throw new NotFoundException("Event not found.");
        db.SetClientRowVersion(e, r.RowVersion);
        Apply(e, r);
        await db.SaveChangesAsync(ct);
        return await GetAsync(id, ct);
    }

    public async Task DeleteAsync(Guid id, CancellationToken ct)
    {
        var e = await db.Events.FirstOrDefaultAsync(x => x.Id == id, ct)
                ?? throw new NotFoundException("Event not found.");
        db.Events.Remove(e); // soft delete
        await db.SaveChangesAsync(ct);
    }

    private static void Apply(ChurchEvent e, EventWriteModel r)
    {
        e.Title = r.Title.Trim();
        e.Date = r.Date ?? throw new BadRequestException("Date is required.");
        e.Description = string.IsNullOrWhiteSpace(r.Description) ? null : r.Description.Trim();
    }

    private static EventDto ToDto(ChurchEvent e, IReadOnlyDictionary<Guid, string> names) => new()
    {
        Id = e.Id,
        Title = e.Title,
        Date = e.Date,
        Description = e.Description,
        RowVersion = e.RowVersion.ToRowVersionString(),
        Audit = new AuditDto
        {
            CreatedAt = e.CreatedAt,
            CreatedByName = e.CreatedBy is { } c && names.TryGetValue(c, out var cn) ? cn : null,
            UpdatedAt = e.UpdatedAt,
            UpdatedByName = e.UpdatedBy is { } u && names.TryGetValue(u, out var un) ? un : null
        }
    };
}
