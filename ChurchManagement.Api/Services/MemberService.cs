using ChurchManagement.Api.Services.Platform;
using ChurchManagement.Api.Services.Tenancy;
using ChurchManagement.Api.Helpers;
using ChurchManagement.Api.Data;
using ChurchManagement.Api.Models;
using ChurchManagement.Api.Models.Entities;
using ChurchManagement.Api.Dtos;
using ChurchManagement.Api.Extensions;
using ChurchManagement.Api.Services.Storage;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace ChurchManagement.Api.Services;

public interface IMemberService
{
    Task<PagedResult<MemberDto>> ListAsync(MemberListQuery query, CancellationToken ct);
    Task<MemberDto> GetAsync(Guid id, CancellationToken ct);
    Task<IReadOnlyList<MemberLookupDto>> LookupAsync(string? search, CancellationToken ct);
    Task<MemberDto> CreateAsync(CreateMemberRequest request, CancellationToken ct);
    Task<MemberDto> UpdateAsync(Guid id, UpdateMemberRequest request, CancellationToken ct);
    Task ArchiveAsync(Guid id, CancellationToken ct);
    Task<MemberDto> RestoreAsync(Guid id, CancellationToken ct);

    Task<Guid> GetMemberIdForUserAsync(Guid userId, CancellationToken ct);
    Task<MemberDto> UpdateMineAsync(Guid userId, UpdateMyProfileRequest request, CancellationToken ct);

    Task<MemberDto> LinkUserAsync(Guid memberId, Guid userId, CancellationToken ct);
    Task<MemberDto> UnlinkUserAsync(Guid memberId, CancellationToken ct);

    Task SetPhotoAsync(Guid memberId, Stream content, long length, CancellationToken ct);
    Task<(Stream Content, string ContentType)> GetPhotoAsync(Guid memberId, CancellationToken ct);
    Task DeletePhotoAsync(Guid memberId, CancellationToken ct);
}

public class MemberService(
    AppDbContext db,
    TimeProvider time,
    IFileStorage storage,
    IOptions<StorageOptions> storageOptions,
    IUserNameLookup names,
    IEntitlementService entitlements,
    ITenantContext tenant) : IMemberService
{
    public async Task<PagedResult<MemberDto>> ListAsync(MemberListQuery query, CancellationToken ct)
    {
        IQueryable<Member> members = query.Archived
            ? db.Members.IgnoreQueryFilters().Where(m => m.IsDeleted && m.TenantId == tenant.TenantId)
            : db.Members;
        members = members.AsNoTracking().Include(m => m.Household);

        if (!string.IsNullOrWhiteSpace(query.Search))
        {
            var t = query.Search.Trim();
            members = members.Where(m =>
                m.FirstName.Contains(t) || m.LastName.Contains(t) ||
                (m.MemberNumber != null && m.MemberNumber.Contains(t)) ||
                (m.OtherNames != null && m.OtherNames.Contains(t)) ||
                (m.Phone != null && m.Phone.Contains(t)) ||
                (m.Email != null && m.Email.Contains(t)));
        }
        if (query.Status is { } status) members = members.Where(m => m.MembershipStatus == status);
        if (query.HouseholdId is { } hid) members = members.Where(m => m.HouseholdId == hid);

        var total = await members.CountAsync(ct);
        var page = await members
            .OrderBy(m => m.LastName).ThenBy(m => m.FirstName).ThenBy(m => m.Id)
            .Skip(query.Skip).Take(query.Take)
            .ToListAsync(ct);

        var lookup = await names.GetNamesAsync(page.SelectMany(m => new[] { m.CreatedBy, m.UpdatedBy }), ct);
        return new PagedResult<MemberDto>
        {
            Items = page.Select(m => ToDto(m, lookup)).ToList(),
            Page = query.Page,
            PageSize = query.Take,
            TotalCount = total
        };
    }

    public async Task<MemberDto> GetAsync(Guid id, CancellationToken ct)
    {
        var m = await db.Members.AsNoTracking().Include(x => x.Household)
                    .FirstOrDefaultAsync(x => x.Id == id, ct)
                ?? throw new NotFoundException("Member not found.");
        var lookup = await names.GetNamesAsync([m.CreatedBy, m.UpdatedBy], ct);
        return ToDto(m, lookup);
    }

    public async Task<IReadOnlyList<MemberLookupDto>> LookupAsync(string? search, CancellationToken ct)
    {
        var q = db.Members.AsNoTracking().Where(m => m.MembershipStatus != MembershipStatus.Deceased);
        if (!string.IsNullOrWhiteSpace(search))
        {
            var t = search.Trim();
            q = q.Where(m => m.FirstName.Contains(t) || m.LastName.Contains(t) || (m.MemberNumber != null && m.MemberNumber.Contains(t)));
        }

        var rows = await q.OrderBy(m => m.LastName).ThenBy(m => m.FirstName).Take(20).ToListAsync(ct);
        return rows.Select(m => new MemberLookupDto { Id = m.Id, FullName = m.FullName }).ToList();
    }

    public async Task<MemberDto> CreateAsync(CreateMemberRequest r, CancellationToken ct)
    {
        await entitlements.RequireMemberRoomAsync(ct);
        await ValidateAsync(r, null, ct);

        var churchId = tenant.Require();
        var prefix = await MemberNumbers.PrefixAsync(db, churchId, ct);
        var m = new Member { MemberNumber = await MemberNumbers.NextAsync(db, churchId, prefix, ct) };
        Apply(m, r);
        db.Members.Add(m);
        await db.SaveChangesAsync(ct);
        return await GetAsync(m.Id, ct);
    }

    public async Task<MemberDto> UpdateAsync(Guid id, UpdateMemberRequest r, CancellationToken ct)
    {
        var m = await db.Members.FirstOrDefaultAsync(x => x.Id == id, ct)
                ?? throw new NotFoundException("Member not found.");

        db.SetClientRowVersion(m, r.RowVersion);
        await ValidateAsync(r, m.Id, ct);
        Apply(m, r);
        await db.SaveChangesAsync(ct);
        return await GetAsync(id, ct);
    }

    public async Task ArchiveAsync(Guid id, CancellationToken ct)
    {
        var m = await db.Members.FirstOrDefaultAsync(x => x.Id == id, ct)
                ?? throw new NotFoundException("Member not found.");
        db.Members.Remove(m); // becomes a soft delete in AppDbContext
        await db.SaveChangesAsync(ct);
    }

    public async Task<MemberDto> RestoreAsync(Guid id, CancellationToken ct)
    {
        var m = await db.Members.IgnoreQueryFilters().FirstOrDefaultAsync(x => x.Id == id && x.IsDeleted && x.TenantId == tenant.TenantId, ct)
                ?? throw new NotFoundException("Archived member not found.");

        // The unique rules may have been taken by someone else while this member was archived.
        if (m.Email is not null && await db.Members.AnyAsync(x => x.Email == m.Email, ct))
            throw new ConflictException("Another member now uses this email, so this member cannot be restored.");
        if (m.UserId is { } uid && await db.Members.AnyAsync(x => x.UserId == uid, ct))
            m.UserId = null;

        m.IsDeleted = false;
        m.DeletedAt = null;
        m.DeletedBy = null;
        await db.SaveChangesAsync(ct);
        return await GetAsync(id, ct);
    }

    public async Task<Guid> GetMemberIdForUserAsync(Guid userId, CancellationToken ct) =>
        await db.Members.Where(m => m.UserId == userId).Select(m => (Guid?)m.Id).FirstOrDefaultAsync(ct)
        ?? throw new NotFoundException("Your account is not linked to a member record yet. Ask an administrator to link it.");

    public async Task<MemberDto> UpdateMineAsync(Guid userId, UpdateMyProfileRequest r, CancellationToken ct)
    {
        var id = await GetMemberIdForUserAsync(userId, ct);
        var m = await db.Members.FirstAsync(x => x.Id == id, ct);

        db.SetClientRowVersion(m, r.RowVersion);

        var email = NormalizeEmail(r.Email);
        if (email is not null && await db.Members.AnyAsync(x => x.Email == email && x.Id != id, ct))
            throw new ConflictException("Another member already uses this email.");

        // Only these three fields: a member cannot change their own status, household or names.
        m.Phone = Clean(r.Phone);
        m.Email = email;
        m.Address = Clean(r.Address);
        await db.SaveChangesAsync(ct);
        return await GetAsync(id, ct);
    }

    public async Task<MemberDto> LinkUserAsync(Guid memberId, Guid userId, CancellationToken ct)
    {
        var m = await db.Members.FirstOrDefaultAsync(x => x.Id == memberId, ct)
                ?? throw new NotFoundException("Member not found.");
        if (!await db.Users.AnyAsync(u => u.Id == userId && u.TenantId == tenant.TenantId, ct))
            throw new NotFoundException("User not found.");
        if (m.UserId is not null && m.UserId != userId)
            throw new ConflictException("This member is already linked to a different user. Unlink first.");
        if (await db.Members.AnyAsync(x => x.UserId == userId && x.Id != memberId, ct))
            throw new ConflictException("This user is already linked to another member.");

        m.UserId = userId;
        await db.SaveChangesAsync(ct);
        return await GetAsync(memberId, ct);
    }

    public async Task<MemberDto> UnlinkUserAsync(Guid memberId, CancellationToken ct)
    {
        var m = await db.Members.FirstOrDefaultAsync(x => x.Id == memberId, ct)
                ?? throw new NotFoundException("Member not found.");
        m.UserId = null;
        await db.SaveChangesAsync(ct);
        return await GetAsync(memberId, ct);
    }

    public async Task SetPhotoAsync(Guid memberId, Stream content, long length, CancellationToken ct)
    {
        var max = storageOptions.Value.MaxPhotoBytes;
        if (length <= 0) throw new BadRequestException("The file is empty.");
        if (length > max) throw new BadRequestException($"The photo must be {max / 1024 / 1024} MB or smaller.");

        var m = await db.Members.FirstOrDefaultAsync(x => x.Id == memberId, ct)
                ?? throw new NotFoundException("Member not found.");

        // Decide the type from the file's own first bytes. The client's file name and Content-Type are not trusted.
        var header = new byte[8];
        var read = await content.ReadAtLeastAsync(header, header.Length, throwOnEndOfStream: false, ct);
        var kind = DetectImage(header.AsSpan(0, read))
                   ?? throw new BadRequestException("Only JPEG and PNG images are allowed.");
        content.Seek(0, SeekOrigin.Begin);

        var oldName = m.PhotoFileName;
        var newName = await storage.SaveAsync(content, kind.Extension, ct);
        m.PhotoFileName = newName;
        m.PhotoContentType = kind.ContentType;

        try
        {
            await db.SaveChangesAsync(ct);
        }
        catch
        {
            storage.Delete(newName); // do not leave an orphan file behind
            throw;
        }

        if (oldName is not null) storage.Delete(oldName);
    }

    public async Task<(Stream Content, string ContentType)> GetPhotoAsync(Guid memberId, CancellationToken ct)
    {
        var m = await db.Members.AsNoTracking().FirstOrDefaultAsync(x => x.Id == memberId, ct)
                ?? throw new NotFoundException("Member not found.");
        if (m.PhotoFileName is null || m.PhotoContentType is null)
            throw new NotFoundException("This member has no photo.");
        return (storage.OpenRead(m.PhotoFileName), m.PhotoContentType);
    }

    public async Task DeletePhotoAsync(Guid memberId, CancellationToken ct)
    {
        var m = await db.Members.FirstOrDefaultAsync(x => x.Id == memberId, ct)
                ?? throw new NotFoundException("Member not found.");
        if (m.PhotoFileName is null) return;

        var old = m.PhotoFileName;
        m.PhotoFileName = null;
        m.PhotoContentType = null;
        await db.SaveChangesAsync(ct);
        storage.Delete(old);
    }

    private async Task ValidateAsync(MemberWriteModel r, Guid? selfId, CancellationToken ct)
    {
        var today = DateOnly.FromDateTime(time.GetUtcNow().UtcDateTime);
        if (r.DateOfBirth > today) throw new BadRequestException("Date of birth cannot be in the future.");
        if (r.JoinDate > today) throw new BadRequestException("Join date cannot be in the future.");
        if (r.BaptismDate > today) throw new BadRequestException("Baptism date cannot be in the future.");
        if (r.DateOfBirth is { } dob && r.BaptismDate is { } bd && bd < dob)
            throw new BadRequestException("Baptism date cannot be before the date of birth.");

        if (r.HouseholdRole is not null && r.HouseholdId is null)
            throw new BadRequestException("A household role needs a household.");

        if (r.HouseholdId is { } hid)
        {
            if (!await db.Households.AnyAsync(h => h.Id == hid, ct))
                throw new BadRequestException("The selected household does not exist.");

            if (r.HouseholdRole == HouseholdRole.Head &&
                await db.Members.AnyAsync(m => m.HouseholdId == hid && m.HouseholdRole == HouseholdRole.Head && m.Id != selfId, ct))
                throw new ConflictException("This household already has a head.");
        }

        var email = NormalizeEmail(r.Email);
        if (email is not null && await db.Members.AnyAsync(m => m.Email == email && m.Id != selfId, ct))
            throw new ConflictException("Another member already uses this email.");
    }

    private static void Apply(Member m, MemberWriteModel r)
    {
        m.FirstName = r.FirstName.Trim();
        m.OtherNames = Clean(r.OtherNames);
        m.LastName = r.LastName.Trim();
        m.Gender = r.Gender ?? throw new BadRequestException("Gender is required.");
        m.DateOfBirth = r.DateOfBirth;
        m.MaritalStatus = r.MaritalStatus;
        m.Phone = Clean(r.Phone);
        m.Email = NormalizeEmail(r.Email);
        m.Address = Clean(r.Address);
        m.MembershipStatus = r.MembershipStatus;
        m.JoinDate = r.JoinDate;
        m.BaptismDate = r.BaptismDate;
        m.HouseholdId = r.HouseholdId;
        m.HouseholdRole = r.HouseholdId is null ? null : r.HouseholdRole;
    }

    private static string? Clean(string? s) => string.IsNullOrWhiteSpace(s) ? null : s.Trim();
    private static string? NormalizeEmail(string? s) => string.IsNullOrWhiteSpace(s) ? null : s.Trim().ToLowerInvariant();

    private static (string ContentType, string Extension)? DetectImage(ReadOnlySpan<byte> h)
    {
        if (h.Length >= 3 && h[0] == 0xFF && h[1] == 0xD8 && h[2] == 0xFF) return ("image/jpeg", ".jpg");
        if (h.Length >= 8 && h[0] == 0x89 && h[1] == 0x50 && h[2] == 0x4E && h[3] == 0x47 &&
            h[4] == 0x0D && h[5] == 0x0A && h[6] == 0x1A && h[7] == 0x0A) return ("image/png", ".png");
        return null;
    }

    private static MemberDto ToDto(Member m, IReadOnlyDictionary<Guid, string> names) => new()
    {
        Id = m.Id,
        MemberNumber = m.MemberNumber,
        FirstName = m.FirstName,
        OtherNames = m.OtherNames,
        LastName = m.LastName,
        FullName = m.FullName,
        Gender = m.Gender,
        DateOfBirth = m.DateOfBirth,
        MaritalStatus = m.MaritalStatus,
        Phone = m.Phone,
        Email = m.Email,
        Address = m.Address,
        MembershipStatus = m.MembershipStatus,
        JoinDate = m.JoinDate,
        BaptismDate = m.BaptismDate,
        HouseholdId = m.HouseholdId,
        HouseholdName = m.Household?.Name,
        HouseholdRole = m.HouseholdRole,
        UserId = m.UserId,
        HasPhoto = m.PhotoFileName is not null,
        IsArchived = m.IsDeleted,
        RowVersion = m.RowVersion.ToRowVersionString(),
        Audit = new AuditDto
        {
            CreatedAt = m.CreatedAt,
            CreatedByName = m.CreatedBy is { } c && names.TryGetValue(c, out var cn) ? cn : null,
            UpdatedAt = m.UpdatedAt,
            UpdatedByName = m.UpdatedBy is { } u && names.TryGetValue(u, out var un) ? un : null
        }
    };
}
