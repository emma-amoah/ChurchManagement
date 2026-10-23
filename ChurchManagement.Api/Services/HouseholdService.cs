using ChurchManagement.Api.Helpers;
using ChurchManagement.Api.Data;
using ChurchManagement.Api.Models.Entities;
using ChurchManagement.Api.Dtos;
using ChurchManagement.Api.Extensions;
using Microsoft.EntityFrameworkCore;

namespace ChurchManagement.Api.Services;

public interface IHouseholdService
{
    Task<PagedResult<HouseholdDto>> ListAsync(HouseholdListQuery query, CancellationToken ct);
    Task<HouseholdDto> GetAsync(Guid id, CancellationToken ct);
    Task<HouseholdDto> CreateAsync(CreateHouseholdRequest request, CancellationToken ct);
    Task<HouseholdDto> UpdateAsync(Guid id, UpdateHouseholdRequest request, CancellationToken ct);
    Task DeleteAsync(Guid id, CancellationToken ct);
}

public class HouseholdService(AppDbContext db, IUserNameLookup names) : IHouseholdService
{
    public async Task<PagedResult<HouseholdDto>> ListAsync(HouseholdListQuery query, CancellationToken ct)
    {
        var q = db.Households.AsNoTracking();
        if (!string.IsNullOrWhiteSpace(query.Search))
        {
            var t = query.Search.Trim();
            q = q.Where(h => h.Name.Contains(t));
        }

        var total = await q.CountAsync(ct);
        var rows = await q.OrderBy(h => h.Name).ThenBy(h => h.Id)
            .Skip(query.Skip).Take(query.Take)
            .Select(h => new { Household = h, Count = h.Members.Count })
            .ToListAsync(ct);

        var lookup = await names.GetNamesAsync(rows.SelectMany(r => new[] { r.Household.CreatedBy, r.Household.UpdatedBy }), ct);
        return new PagedResult<HouseholdDto>
        {
            Items = rows.Select(r => ToDto(r.Household, r.Count, null, lookup)).ToList(),
            Page = query.Page,
            PageSize = query.Take,
            TotalCount = total
        };
    }

    public async Task<HouseholdDto> GetAsync(Guid id, CancellationToken ct)
    {
        var h = await db.Households.AsNoTracking().FirstOrDefaultAsync(x => x.Id == id, ct)
                ?? throw new NotFoundException("Household not found.");

        var members = await db.Members.AsNoTracking()
            .Where(m => m.HouseholdId == id)
            .OrderBy(m => m.HouseholdRole).ThenBy(m => m.LastName).ThenBy(m => m.FirstName)
            .ToListAsync(ct);

        var lookup = await names.GetNamesAsync([h.CreatedBy, h.UpdatedBy], ct);
        return ToDto(h, members.Count,
            members.Select(m => new HouseholdMemberDto { Id = m.Id, FullName = m.FullName, HouseholdRole = m.HouseholdRole }).ToList(),
            lookup);
    }

    public async Task<HouseholdDto> CreateAsync(CreateHouseholdRequest r, CancellationToken ct)
    {
        await EnsureNameFreeAsync(r.Name, null, ct);

        var h = new Household();
        Apply(h, r);
        db.Households.Add(h);
        await db.SaveChangesAsync(ct);
        return await GetAsync(h.Id, ct);
    }

    public async Task<HouseholdDto> UpdateAsync(Guid id, UpdateHouseholdRequest r, CancellationToken ct)
    {
        var h = await db.Households.FirstOrDefaultAsync(x => x.Id == id, ct)
                ?? throw new NotFoundException("Household not found.");

        db.SetClientRowVersion(h, r.RowVersion);
        await EnsureNameFreeAsync(r.Name, id, ct);
        Apply(h, r);
        await db.SaveChangesAsync(ct);
        return await GetAsync(id, ct);
    }

    public async Task DeleteAsync(Guid id, CancellationToken ct)
    {
        var h = await db.Households.FirstOrDefaultAsync(x => x.Id == id, ct)
                ?? throw new NotFoundException("Household not found.");

        if (await db.Members.AnyAsync(m => m.HouseholdId == id, ct))
            throw new ConflictException("This household still has members. Move or archive them first.");

        db.Households.Remove(h); // soft delete
        await db.SaveChangesAsync(ct);
    }

    private async Task EnsureNameFreeAsync(string name, Guid? selfId, CancellationToken ct)
    {
        var n = name.Trim();
        if (await db.Households.AnyAsync(h => h.Name == n && h.Id != selfId, ct))
            throw new ConflictException("A household with this name already exists.");
    }

    private static void Apply(Household h, HouseholdWriteModel r)
    {
        h.Name = r.Name.Trim();
        h.Address = string.IsNullOrWhiteSpace(r.Address) ? null : r.Address.Trim();
        h.Phone = string.IsNullOrWhiteSpace(r.Phone) ? null : r.Phone.Trim();
    }

    private static HouseholdDto ToDto(Household h, int count, IReadOnlyList<HouseholdMemberDto>? members,
        IReadOnlyDictionary<Guid, string> names) => new()
    {
        Id = h.Id,
        Name = h.Name,
        Address = h.Address,
        Phone = h.Phone,
        MemberCount = count,
        Members = members,
        RowVersion = h.RowVersion.ToRowVersionString(),
        Audit = new AuditDto
        {
            CreatedAt = h.CreatedAt,
            CreatedByName = h.CreatedBy is { } c && names.TryGetValue(c, out var cn) ? cn : null,
            UpdatedAt = h.UpdatedAt,
            UpdatedByName = h.UpdatedBy is { } u && names.TryGetValue(u, out var un) ? un : null
        }
    };
}
