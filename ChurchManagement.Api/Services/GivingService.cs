using ChurchManagement.Api.Helpers;
using ChurchManagement.Api.Data;
using ChurchManagement.Api.Models;
using ChurchManagement.Api.Models.Entities;
using ChurchManagement.Api.Dtos;
using ChurchManagement.Api.Extensions;
using Microsoft.EntityFrameworkCore;

namespace ChurchManagement.Api.Services;

public interface IGivingService
{
    // types
    Task<PagedResult<GivingTypeDto>> ListTypesAsync(GivingTypeListQuery query, CancellationToken ct);
    Task<GivingTypeDto> CreateTypeAsync(CreateGivingTypeRequest request, CancellationToken ct);
    Task<GivingTypeDto> UpdateTypeAsync(Guid id, UpdateGivingTypeRequest request, CancellationToken ct);
    Task DeleteTypeAsync(Guid id, CancellationToken ct);

    // batches
    Task<PagedResult<GivingBatchDto>> ListBatchesAsync(GivingBatchListQuery query, CancellationToken ct);
    Task<GivingBatchDto> GetBatchAsync(Guid id, CancellationToken ct);
    Task<GivingBatchDto> CreateBatchAsync(CreateGivingBatchRequest request, CancellationToken ct);
    Task<GivingBatchDto> UpdateBatchAsync(Guid id, UpdateGivingBatchRequest request, CancellationToken ct);
    Task<GivingBatchDto> CloseBatchAsync(Guid id, CloseGivingBatchRequest request, CancellationToken ct);
    Task<GivingBatchDto> ReopenBatchAsync(Guid id, ReopenGivingBatchRequest request, CancellationToken ct);
    Task<GivingBatchDto> BankBatchAsync(Guid id, BankGivingBatchRequest request, CancellationToken ct);
    Task<GivingBatchDto> UnbankBatchAsync(Guid id, UnbankGivingBatchRequest request, CancellationToken ct);
    Task DeleteBatchAsync(Guid id, CancellationToken ct);

    // records
    Task<PagedResult<GivingRecordDto>> ListRecordsAsync(Guid batchId, PagedQuery query, CancellationToken ct);
    Task<GivingRecordDto> CreateRecordAsync(Guid batchId, CreateGivingRecordRequest request, CancellationToken ct);
    Task<GivingRecordDto> UpdateRecordAsync(Guid id, UpdateGivingRecordRequest request, CancellationToken ct);
    Task VoidRecordAsync(Guid id, VoidGivingRecordRequest request, CancellationToken ct);

    // member's own giving
    Task<MyGivingPage> MineAsync(Guid userId, MyGivingQuery query, CancellationToken ct);
}

public class GivingService(
    AppDbContext db,
    ICurrentUser currentUser,
    TimeProvider time,
    IUserNameLookup names,
    ILogger<GivingService> logger) : IGivingService
{
    private DateTime Now => time.GetUtcNow().UtcDateTime;
    private DateOnly Today => DateOnly.FromDateTime(Now);

    public async Task<PagedResult<GivingTypeDto>> ListTypesAsync(GivingTypeListQuery query, CancellationToken ct)
    {
        var q = db.GivingTypes.AsNoTracking();
        if (query.IsActive is { } active) q = q.Where(t => t.IsActive == active);

        var total = await q.CountAsync(ct);
        var page = await q.OrderBy(t => t.Name).ThenBy(t => t.Id).Skip(query.Skip).Take(query.Take).ToListAsync(ct);
        return new PagedResult<GivingTypeDto>
        {
            Items = page.Select(ToDto).ToList(),
            Page = query.Page,
            PageSize = query.Take,
            TotalCount = total
        };
    }

    public async Task<GivingTypeDto> CreateTypeAsync(CreateGivingTypeRequest r, CancellationToken ct)
    {
        await EnsureTypeNameFreeAsync(r.Name, null, ct);
        var t = new GivingType();
        Apply(t, r);
        db.GivingTypes.Add(t);
        await db.SaveChangesAsync(ct);
        return ToDto(t);
    }

    public async Task<GivingTypeDto> UpdateTypeAsync(Guid id, UpdateGivingTypeRequest r, CancellationToken ct)
    {
        var t = await db.GivingTypes.FirstOrDefaultAsync(x => x.Id == id, ct)
                ?? throw new NotFoundException("Giving type not found.");
        db.SetClientRowVersion(t, r.RowVersion);
        await EnsureTypeNameFreeAsync(r.Name, id, ct);
        Apply(t, r);
        await db.SaveChangesAsync(ct);
        return ToDto(t);
    }

    public async Task DeleteTypeAsync(Guid id, CancellationToken ct)
    {
        var t = await db.GivingTypes.FirstOrDefaultAsync(x => x.Id == id, ct)
                ?? throw new NotFoundException("Giving type not found.");
        if (await db.GivingRecords.AnyAsync(x => x.GivingTypeId == id, ct))
            throw new ConflictException("This type has giving records. Deactivate it instead of deleting it.");

        db.GivingTypes.Remove(t); // soft delete
        await db.SaveChangesAsync(ct);
    }

    public async Task<PagedResult<GivingBatchDto>> ListBatchesAsync(GivingBatchListQuery query, CancellationToken ct)
    {
        if (query.From > query.To) throw new BadRequestException("'from' cannot be after 'to'.");

        var q = db.GivingBatches.AsNoTracking();
        if (query.Status is { } status) q = q.Where(b => b.Status == status);
        if (query.From is { } from) q = q.Where(b => b.Date >= from);
        if (query.To is { } to) q = q.Where(b => b.Date <= to);
        if (query.Banked is { } banked) q = q.Where(b => (b.BankedOn != null) == banked);

        var total = await q.CountAsync(ct);
        var page = await q.OrderByDescending(b => b.Date).ThenByDescending(b => b.CreatedAt).ThenBy(b => b.Id)
            .Skip(query.Skip).Take(query.Take).ToListAsync(ct);

        var totals = await TotalsAsync(page.Select(b => b.Id).ToList(), ct);
        var lookup = await names.GetNamesAsync(page.SelectMany(b => new[] { b.CreatedBy, b.UpdatedBy, b.ClosedBy, b.BankedBy }), ct);

        return new PagedResult<GivingBatchDto>
        {
            Items = page.Select(b => ToDto(b, totals.GetValueOrDefault(b.Id), lookup)).ToList(),
            Page = query.Page,
            PageSize = query.Take,
            TotalCount = total
        };
    }

    public async Task<GivingBatchDto> GetBatchAsync(Guid id, CancellationToken ct)
    {
        var b = await db.GivingBatches.AsNoTracking().FirstOrDefaultAsync(x => x.Id == id, ct)
                ?? throw new NotFoundException("Giving batch not found.");
        var totals = await TotalsAsync([id], ct);
        var lookup = await names.GetNamesAsync([b.CreatedBy, b.UpdatedBy, b.ClosedBy], ct);
        return ToDto(b, totals.GetValueOrDefault(id), lookup);
    }

    public async Task<GivingBatchDto> CreateBatchAsync(CreateGivingBatchRequest r, CancellationToken ct)
    {
        await ValidateBatchAsync(r, ct);
        var b = new GivingBatch { Status = GivingBatchStatus.Open };
        Apply(b, r);
        db.GivingBatches.Add(b);
        await db.SaveChangesAsync(ct);
        return await GetBatchAsync(b.Id, ct);
    }

    public async Task<GivingBatchDto> UpdateBatchAsync(Guid id, UpdateGivingBatchRequest r, CancellationToken ct)
    {
        var b = await db.GivingBatches.FirstOrDefaultAsync(x => x.Id == id, ct)
                ?? throw new NotFoundException("Giving batch not found.");
        EnsureOpen(b);
        db.SetClientRowVersion(b, r.RowVersion);
        await ValidateBatchAsync(r, ct);
        Apply(b, r);
        await db.SaveChangesAsync(ct);
        return await GetBatchAsync(id, ct);
    }

    // Closing freezes the batch. The records must add up to EXACTLY the declared total.
    // Because every record change also bumps the batch's rowVersion, a record added while someone
    // is closing makes the close fail with 409 instead of slipping past the check.
    public async Task<GivingBatchDto> CloseBatchAsync(Guid id, CloseGivingBatchRequest r, CancellationToken ct)
    {
        var b = await db.GivingBatches.FirstOrDefaultAsync(x => x.Id == id, ct)
                ?? throw new NotFoundException("Giving batch not found.");
        db.SetClientRowVersion(b, r.RowVersion);
        EnsureOpen(b);

        var totals = (await TotalsAsync([id], ct)).GetValueOrDefault(id);
        if (totals.Count == 0)
            throw new ConflictException("An empty batch cannot be closed.");
        if (totals.Sum != b.DeclaredTotal)
            throw new ConflictException(
                $"The records add up to {totals.Sum:N2} but the declared total is {b.DeclaredTotal:N2} " +
                $"(difference {b.DeclaredTotal - totals.Sum:N2}). Fix the records or the declared total first.");

        b.Status = GivingBatchStatus.Closed;
        b.ClosedAt = Now;
        b.ClosedBy = currentUser.UserId;
        await db.SaveChangesAsync(ct);
        logger.LogInformation("Giving batch {BatchId} closed by {UserId}", id, currentUser.UserId);
        return await GetBatchAsync(id, ct);
    }

    public async Task<GivingBatchDto> ReopenBatchAsync(Guid id, ReopenGivingBatchRequest r, CancellationToken ct)
    {
        var b = await db.GivingBatches.FirstOrDefaultAsync(x => x.Id == id, ct)
                ?? throw new NotFoundException("Giving batch not found.");
        if (b.Status != GivingBatchStatus.Closed)
            throw new ConflictException("Only a closed batch can be reopened.");
        if (b.BankedOn is not null)
            throw new ConflictException("This batch is marked as banked. Remove the banked mark first.");

        b.Status = GivingBatchStatus.Open;
        b.ClosedAt = null;
        b.ClosedBy = null;
        await db.SaveChangesAsync(ct);

        // The reason is part of the audit trail.
        logger.LogWarning("Giving batch {BatchId} REOPENED by {UserId}. Reason: {Reason}", id, currentUser.UserId, r.Reason.Trim());
        return await GetBatchAsync(id, ct);
    }

    // Records that the counted money has reached the bank. Only a closed batch can be banked.
    public async Task<GivingBatchDto> BankBatchAsync(Guid id, BankGivingBatchRequest r, CancellationToken ct)
    {
        var b = await db.GivingBatches.FirstOrDefaultAsync(x => x.Id == id, ct)
                ?? throw new NotFoundException("Giving batch not found.");
        db.SetClientRowVersion(b, r.RowVersion);

        var problem = BankingRules.CheckBanking(b.Status, b.BankedOn is not null, r.BankedOn!.Value, b.Date, Today);
        if (problem is not null) throw new ConflictException(problem);

        b.BankedOn = r.BankedOn;
        b.BankedReference = string.IsNullOrWhiteSpace(r.Reference) ? null : r.Reference.Trim();
        b.BankedAt = Now;
        b.BankedBy = currentUser.UserId;
        await db.SaveChangesAsync(ct);
        logger.LogInformation("Giving batch {BatchId} marked banked by {UserId}", id, currentUser.UserId);
        return await GetBatchAsync(id, ct);
    }

    // Exceptional step (Admin only, reason logged): the deposit was wrong or reversed
    public async Task<GivingBatchDto> UnbankBatchAsync(Guid id, UnbankGivingBatchRequest r, CancellationToken ct)
    {
        var b = await db.GivingBatches.FirstOrDefaultAsync(x => x.Id == id, ct)
                ?? throw new NotFoundException("Giving batch not found.");
        db.SetClientRowVersion(b, r.RowVersion);
        if (b.BankedOn is null) throw new ConflictException("This batch is not marked as banked.");

        b.BankedOn = null;
        b.BankedReference = null;
        b.BankedAt = null;
        b.BankedBy = null;
        await db.SaveChangesAsync(ct);
        logger.LogWarning("Giving batch {BatchId} UNBANKED by {UserId}. Reason: {Reason}", id, currentUser.UserId, r.Reason.Trim());
        return await GetBatchAsync(id, ct);
    }

    public async Task DeleteBatchAsync(Guid id, CancellationToken ct)
    {
        var b = await db.GivingBatches.FirstOrDefaultAsync(x => x.Id == id, ct)
                ?? throw new NotFoundException("Giving batch not found.");
        EnsureOpen(b);
        if (await db.GivingRecords.AnyAsync(x => x.BatchId == id, ct))
            throw new ConflictException("This batch has records. Void them first.");

        db.GivingBatches.Remove(b); // soft delete
        await db.SaveChangesAsync(ct);
    }

    public async Task<PagedResult<GivingRecordDto>> ListRecordsAsync(Guid batchId, PagedQuery query, CancellationToken ct)
    {
        if (!await db.GivingBatches.AnyAsync(b => b.Id == batchId, ct))
            throw new NotFoundException("Giving batch not found.");

        var q = db.GivingRecords.AsNoTracking().Include(x => x.Member).Include(x => x.GivingType).Where(x => x.BatchId == batchId);
        var total = await q.CountAsync(ct);
        var page = await q.OrderBy(x => x.CreatedAt).ThenBy(x => x.Id).Skip(query.Skip).Take(query.Take).ToListAsync(ct);
        var lookup = await names.GetNamesAsync(page.SelectMany(x => new[] { x.CreatedBy, x.UpdatedBy }), ct);

        return new PagedResult<GivingRecordDto>
        {
            Items = page.Select(x => ToDto(x, lookup)).ToList(),
            Page = query.Page,
            PageSize = query.Take,
            TotalCount = total
        };
    }

    public async Task<GivingRecordDto> CreateRecordAsync(Guid batchId, CreateGivingRecordRequest r, CancellationToken ct)
    {
        var batch = await db.GivingBatches.FirstOrDefaultAsync(b => b.Id == batchId, ct)
                    ?? throw new NotFoundException("Giving batch not found.");
        EnsureOpen(batch);
        await ValidateRecordAsync(r, ct);

        var rec = new GivingRecord { BatchId = batchId };
        Apply(rec, r);
        db.GivingRecords.Add(rec);
        Touch(batch);
        await db.SaveChangesAsync(ct);
        return await GetRecordAsync(rec.Id, ct);
    }

    public async Task<GivingRecordDto> UpdateRecordAsync(Guid id, UpdateGivingRecordRequest r, CancellationToken ct)
    {
        var rec = await db.GivingRecords.Include(x => x.Batch).FirstOrDefaultAsync(x => x.Id == id, ct)
                  ?? throw new NotFoundException("Giving record not found.");
        EnsureOpen(rec.Batch);
        db.SetClientRowVersion(rec, r.RowVersion);
        await ValidateRecordAsync(r, ct);
        Apply(rec, r);
        Touch(rec.Batch);
        await db.SaveChangesAsync(ct);
        return await GetRecordAsync(id, ct);
    }

    // Money is never hard-deleted: voiding hides the row and keeps the reason. Only in an open batch
    public async Task VoidRecordAsync(Guid id, VoidGivingRecordRequest r, CancellationToken ct)
    {
        var rec = await db.GivingRecords.Include(x => x.Batch).FirstOrDefaultAsync(x => x.Id == id, ct)
                  ?? throw new NotFoundException("Giving record not found.");
        EnsureOpen(rec.Batch);
        db.SetClientRowVersion(rec, r.RowVersion);

        rec.VoidReason = r.Reason.Trim();
        db.GivingRecords.Remove(rec); // soft delete + VoidReason
        Touch(rec.Batch);
        await db.SaveChangesAsync(ct);
        logger.LogInformation("Giving record {RecordId} voided by {UserId}", id, currentUser.UserId);
    }

    public async Task<MyGivingPage> MineAsync(Guid userId, MyGivingQuery query, CancellationToken ct)
    {
        var memberId = await db.Members.Where(m => m.UserId == userId).Select(m => (Guid?)m.Id).FirstOrDefaultAsync(ct);
        if (memberId is null)
            return new MyGivingPage { Page = query.Page, PageSize = query.Take };

        var year = query.Year ?? Today.Year;
        var start = new DateOnly(year, 1, 1);
        var end = new DateOnly(year, 12, 31);

        var q = db.GivingRecords.AsNoTracking().Where(x => x.MemberId == memberId && x.GivenOn >= start && x.GivenOn <= end);
        var total = await q.CountAsync(ct);
        var sum = await q.SumAsync(x => (decimal?)x.Amount, ct) ?? 0m;
        var page = await q.OrderByDescending(x => x.GivenOn).ThenBy(x => x.Id)
            .Skip(query.Skip).Take(query.Take)
            .Select(x => new MyGivingDto
            {
                Id = x.Id,
                GivenOn = x.GivenOn,
                Amount = x.Amount,
                GivingTypeName = x.GivingType.Name,
                Method = x.Method
            })
            .ToListAsync(ct);

        return new MyGivingPage { Items = page, Page = query.Page, PageSize = query.Take, TotalCount = total, TotalAmount = sum };
    }

    private static void EnsureOpen(GivingBatch b)
    {
        if (b.Status != GivingBatchStatus.Open)
            throw new ConflictException("This batch is closed. Ask an administrator to reopen it.");
    }

    // Marks the batch as changed so its rowVersion moves whenever one of its records changes
    private void Touch(GivingBatch b) => db.Entry(b).Property(x => x.DeclaredTotal).IsModified = true;

    private async Task<Dictionary<Guid, (int Count, decimal Sum)>> TotalsAsync(List<Guid> batchIds, CancellationToken ct)
    {
        var rows = await db.GivingRecords.AsNoTracking()
            .Where(x => batchIds.Contains(x.BatchId))
            .GroupBy(x => x.BatchId)
            .Select(g => new { BatchId = g.Key, Count = g.Count(), Sum = g.Sum(x => x.Amount) })
            .ToListAsync(ct);
        return rows.ToDictionary(x => x.BatchId, x => (x.Count, x.Sum));
    }

    private async Task<GivingRecordDto> GetRecordAsync(Guid id, CancellationToken ct)
    {
        var rec = await db.GivingRecords.AsNoTracking().Include(x => x.Member).Include(x => x.GivingType)
                      .FirstOrDefaultAsync(x => x.Id == id, ct)
                  ?? throw new NotFoundException("Giving record not found.");
        var lookup = await names.GetNamesAsync([rec.CreatedBy, rec.UpdatedBy], ct);
        return ToDto(rec, lookup);
    }

    private async Task ValidateBatchAsync(GivingBatchWriteModel r, CancellationToken ct)
    {
        var date = r.Date ?? throw new BadRequestException("Date is required.");
        if (date > Today) throw new BadRequestException("The batch date cannot be in the future.");
        if (r.GatheringId is { } gid && !await db.Gatherings.AnyAsync(g => g.Id == gid, ct))
            throw new BadRequestException("The selected gathering does not exist.");
        EnsureTwoDecimals(r.DeclaredTotal, "Declared total");
    }

    private async Task ValidateRecordAsync(GivingRecordWriteModel r, CancellationToken ct)
    {
        if (r.Amount <= 0) throw new BadRequestException("Amount must be greater than zero.");
        EnsureTwoDecimals(r.Amount, "Amount");

        var givenOn = r.GivenOn ?? throw new BadRequestException("GivenOn is required.");
        if (givenOn > Today) throw new BadRequestException("The gift date cannot be in the future.");

        var typeId = r.GivingTypeId ?? throw new BadRequestException("GivingTypeId is required.");
        if (!await db.GivingTypes.AnyAsync(t => t.Id == typeId && t.IsActive, ct))
            throw new BadRequestException("The giving type does not exist or is inactive.");

        if (r.MemberId is { } mid && !await db.Members.AnyAsync(m => m.Id == mid, ct))
            throw new BadRequestException("The member does not exist.");
    }

    private static void EnsureTwoDecimals(decimal value, string what)
    {
        if (decimal.Round(value, 2) != value)
            throw new BadRequestException($"{what} can have at most 2 decimal places.");
    }

    private async Task EnsureTypeNameFreeAsync(string name, Guid? selfId, CancellationToken ct)
    {
        var n = name.Trim();
        if (await db.GivingTypes.AnyAsync(t => t.Name == n && t.Id != selfId, ct))
            throw new ConflictException("A giving type with this name already exists.");
    }

    private static void Apply(GivingType t, GivingTypeWriteModel r)
    {
        t.Name = r.Name.Trim();
        t.Description = string.IsNullOrWhiteSpace(r.Description) ? null : r.Description.Trim();
        t.IsActive = r.IsActive;
    }

    private static void Apply(GivingBatch b, GivingBatchWriteModel r)
    {
        b.Date = r.Date ?? throw new BadRequestException("Date is required.");
        b.Description = string.IsNullOrWhiteSpace(r.Description) ? null : r.Description.Trim();
        b.GatheringId = r.GatheringId;
        b.DeclaredTotal = r.DeclaredTotal;
    }

    private static void Apply(GivingRecord x, GivingRecordWriteModel r)
    {
        x.MemberId = r.MemberId;
        x.GivingTypeId = r.GivingTypeId ?? throw new BadRequestException("GivingTypeId is required.");
        x.Amount = r.Amount;
        x.Method = r.Method ?? throw new BadRequestException("Method is required.");
        x.Reference = string.IsNullOrWhiteSpace(r.Reference) ? null : r.Reference.Trim();
        x.GivenOn = r.GivenOn ?? throw new BadRequestException("GivenOn is required.");
        x.Notes = string.IsNullOrWhiteSpace(r.Notes) ? null : r.Notes.Trim();
    }

    private static GivingTypeDto ToDto(GivingType t) => new()
    {
        Id = t.Id,
        Name = t.Name,
        Description = t.Description,
        IsActive = t.IsActive,
        RowVersion = t.RowVersion.ToRowVersionString()
    };

    private static GivingBatchDto ToDto(GivingBatch b, (int Count, decimal Sum) totals, IReadOnlyDictionary<Guid, string> names) => new()
    {
        Id = b.Id,
        Date = b.Date,
        Description = b.Description,
        GatheringId = b.GatheringId,
        DeclaredTotal = b.DeclaredTotal,
        RecordsTotal = totals.Sum,
        RecordCount = totals.Count,
        Status = b.Status,
        ClosedAt = b.ClosedAt,
        ClosedByName = b.ClosedBy is { } c && names.TryGetValue(c, out var cn) ? cn : null,
        BankedOn = b.BankedOn,
        BankedReference = b.BankedReference,
        BankedByName = b.BankedBy is { } bk && names.TryGetValue(bk, out var bn) ? bn : null,
        RowVersion = b.RowVersion.ToRowVersionString(),
        Audit = Audit(b, names)
    };

    private static GivingRecordDto ToDto(GivingRecord x, IReadOnlyDictionary<Guid, string> names) => new()
    {
        Id = x.Id,
        BatchId = x.BatchId,
        MemberId = x.MemberId,
        // A member that has since been archived is hidden by the query filter, so say so instead of showing nothing.
        MemberName = x.MemberId is null ? null : x.Member?.FullName ?? "(archived member)",
        GivingTypeId = x.GivingTypeId,
        GivingTypeName = x.GivingType.Name,
        Amount = x.Amount,
        Method = x.Method,
        Reference = x.Reference,
        GivenOn = x.GivenOn,
        Notes = x.Notes,
        RowVersion = x.RowVersion.ToRowVersionString(),
        Audit = Audit(x, names)
    };

    private static AuditDto Audit(BaseEntity e, IReadOnlyDictionary<Guid, string> names) => new()
    {
        CreatedAt = e.CreatedAt,
        CreatedByName = e.CreatedBy is { } c && names.TryGetValue(c, out var cn) ? cn : null,
        UpdatedAt = e.UpdatedAt,
        UpdatedByName = e.UpdatedBy is { } u && names.TryGetValue(u, out var un) ? un : null
    };
}
