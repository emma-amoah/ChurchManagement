using ChurchManagement.Api.Data;
using ChurchManagement.Api.Dtos;
using ChurchManagement.Api.Models;
using Microsoft.EntityFrameworkCore;

namespace ChurchManagement.Api.Services;

public interface ITreasurerDeskService
{
    Task<TreasurerDeskDto> GetAsync(CancellationToken ct);
}

public class TreasurerDeskService(AppDbContext db, TimeProvider time) : ITreasurerDeskService
{
    private const int MaxBatches = 8;

    public async Task<TreasurerDeskDto> GetAsync(CancellationToken ct)
    {
        var now = time.GetUtcNow().UtcDateTime;
        var monthStart = new DateOnly(now.Year, now.Month, 1);
        var monthStartUtc = new DateTime(now.Year, now.Month, 1, 0, 0, 0, DateTimeKind.Utc);

        var pending = await db.GiftClaims.AsNoTracking()
            .Where(c => c.Status == GiftClaimStatus.Pending)
            .GroupBy(_ => 1)
            .Select(g => new { Count = g.Count(), Sum = g.Sum(c => c.Amount), Oldest = g.Min(c => c.SentOn) })
            .FirstOrDefaultAsync(ct);

        var confirmedMomo = await db.GiftClaims.AsNoTracking()
            .Where(c => c.Status == GiftClaimStatus.Confirmed && c.ReviewedAt >= monthStartUtc)
            .SumAsync(c => (decimal?)c.Amount, ct) ?? 0m;

        // Batches that still need work, plus the ones banked this month (for the banked total)
        var batches = await db.GivingBatches.AsNoTracking()
            .Where(b => b.BankedOn == null || b.BankedOn >= monthStart)
            .Select(b => new { b.Id, b.Date, b.Description, b.DeclaredTotal, b.Status, b.BankedOn })
            .ToListAsync(ct);

        var ids = batches.Select(b => b.Id).ToList();
        var totals = await db.GivingRecords.AsNoTracking()
            .Where(r => ids.Contains(r.BatchId))
            .GroupBy(r => r.BatchId)
            .Select(g => new { g.Key, Sum = g.Sum(r => r.Amount) })
            .ToDictionaryAsync(x => x.Key, x => x.Sum, ct);
        decimal TotalOf(Guid id) => totals.TryGetValue(id, out var s) ? s : 0m;

        var banked = batches.Where(b => b.BankedOn is not null).Sum(b => TotalOf(b.Id));

        var work = batches
            .Where(b => b.BankedOn is null)
            .Select(b => new DeskBatchDto
            {
                Id = b.Id,
                Date = b.Date,
                Description = b.Description,
                DeclaredTotal = b.DeclaredTotal,
                RecordsTotal = TotalOf(b.Id),
                State = b.Status == GivingBatchStatus.Closed
                    ? "NotBanked"
                    : b.DeclaredTotal == TotalOf(b.Id) ? "ReadyToClose" : "OutOfBalance"
            })
            .OrderBy(b => b.Date)
            .ToList();

        var notBanked = work.Where(b => b.State == "NotBanked").ToList();

        return new TreasurerDeskDto
        {
            PendingClaimCount = pending?.Count ?? 0,
            PendingClaimAmount = pending?.Sum ?? 0m,
            OldestPendingSentOn = pending?.Oldest,
            NotBankedCount = notBanked.Count,
            NotBankedAmount = notBanked.Sum(b => b.RecordsTotal),
            OldestNotBankedDate = notBanked.Count > 0 ? notBanked.Min(b => b.Date) : null,
            OpenBatchCount = work.Count - notBanked.Count,
            ConfirmedMomoThisMonth = confirmedMomo,
            BankedThisMonth = banked,
            Batches = work.Take(MaxBatches).ToList()
        };
    }
}
