using ChurchManagement.Api.Data;
using ChurchManagement.Api.Dtos;
using ChurchManagement.Api.Helpers;
using ChurchManagement.Api.Models;
using ChurchManagement.Api.Models.Entities;
using ChurchManagement.Api.Services.Tenancy;
using Microsoft.EntityFrameworkCore;

namespace ChurchManagement.Api.Services.Sms;

// A church's prepaid text credit. The monthly allowance of the plan is used first; the wallet only covers what goes beyond it.
public interface ISmsWalletService
{
    // The current church's balance and latest history
    Task<SmsWalletDto> GetAsync(CancellationToken ct);

    // Takes credit for a broadcast that is being queued. Does NOT save: the caller saves it together with the broadcast.
    Task TakeAsync(int amount, Guid broadcastId, CancellationToken ct);

    // Gives back credit for texts of a finished broadcast that could not be delivered. Saves. Safe to call again.
    Task RefundFailedAsync(Guid broadcastId, CancellationToken ct);

    // Platform administrator: add (or take away) credit for any church. Saves.
    Task<SmsWalletDto> AdjustAsync(Guid churchId, int amount, string? note, CancellationToken ct);
}

public class SmsWalletService(AppDbContext db, ITenantContext tenant) : ISmsWalletService
{
    private const int HistoryLength = 30;
    private const int MaxAdjustment = 1_000_000;

    public Task<SmsWalletDto> GetAsync(CancellationToken ct) => LoadAsync(tenant.Require(), ct);

    public async Task TakeAsync(int amount, Guid broadcastId, CancellationToken ct)
    {
        if (amount <= 0) return;
        var churchId = tenant.Require();
        var church = await db.Tenants.FirstOrDefaultAsync(t => t.Id == churchId, ct)
                     ?? throw new NotFoundException("Church not found.");
        if (church.SmsCredits < amount)
            throw new BadRequestException($"This needs {amount} text credits and you have {church.SmsCredits}. Add more credit or send to fewer people.");

        church.SmsCredits -= amount;
        db.SmsCreditEntries.Add(new SmsCreditEntry
        {
            TenantId = churchId,
            Kind = SmsCreditKind.Spend,
            Amount = -amount,
            Reference = $"spend:{broadcastId}",
            Note = "Texts sent"
        });
    }

    public async Task RefundFailedAsync(Guid broadcastId, CancellationToken ct)
    {
        var spendRef = $"spend:{broadcastId}";
        var refundRef = $"refund:{broadcastId}";

        var spent = await db.SmsCreditEntries.AsNoTracking()
            .Where(e => e.Reference == spendRef).Select(e => (int?)e.Amount).FirstOrDefaultAsync(ct);
        if (spent is not { } amount || amount >= 0) return; // nothing was taken from the wallet for this broadcast

        if (await db.SmsCreditEntries.AnyAsync(e => e.Reference == refundRef, ct)) return; // already given back

        var failed = await db.SmsRecipients.AsNoTracking()
            .Where(r => r.BroadcastId == broadcastId && r.Status == SmsRecipientStatus.Failed)
            .SumAsync(r => (int?)r.Segments, ct) ?? 0;

        // Never more than was taken from the wallet: the rest of the failed texts were covered by the plan's allowance
        var refund = Math.Min(-amount, failed);
        if (refund <= 0) return;

        var churchId = tenant.Require();
        var church = await db.Tenants.FirstOrDefaultAsync(t => t.Id == churchId, ct)
                     ?? throw new NotFoundException("Church not found.");
        church.SmsCredits += refund;
        db.SmsCreditEntries.Add(new SmsCreditEntry
        {
            TenantId = churchId,
            Kind = SmsCreditKind.Refund,
            Amount = refund,
            Reference = refundRef,
            Note = "Texts that could not be delivered"
        });
        await db.SaveChangesAsync(ct);
    }

    public async Task<SmsWalletDto> AdjustAsync(Guid churchId, int amount, string? note, CancellationToken ct)
    {
        if (amount == 0 || Math.Abs(amount) > MaxAdjustment)
            throw new BadRequestException($"Enter an amount between 1 and {MaxAdjustment:N0}, plus to add credit or minus to take it away.");

        var church = await db.Tenants.FirstOrDefaultAsync(t => t.Id == churchId, ct)
                     ?? throw new NotFoundException("Church not found.");
        if (church.SmsCredits + amount < 0)
            throw new BadRequestException($"This church has {church.SmsCredits} credits, so {-amount} cannot be taken away.");

        church.SmsCredits += amount;
        var cleaned = string.IsNullOrWhiteSpace(note) ? null : note.Trim();
        db.SmsCreditEntries.Add(new SmsCreditEntry
        {
            TenantId = churchId,
            Kind = SmsCreditKind.Adjustment,
            Amount = amount,
            Note = cleaned is { Length: > 200 } ? cleaned[..200] : cleaned
        });
        await db.SaveChangesAsync(ct);
        return await LoadAsync(churchId, ct);
    }

    // Read by church id with the church filter off, so it works for the platform administrator too (deleted rows left out)
    private async Task<SmsWalletDto> LoadAsync(Guid churchId, CancellationToken ct)
    {
        var credits = await db.Tenants.AsNoTracking().Where(t => t.Id == churchId).Select(t => (int?)t.SmsCredits).FirstOrDefaultAsync(ct)
                      ?? throw new NotFoundException("Church not found.");
        var entries = await db.SmsCreditEntries.IgnoreQueryFilters().AsNoTracking()
            .Where(e => e.TenantId == churchId && !e.IsDeleted)
            .OrderByDescending(e => e.CreatedAt).ThenByDescending(e => e.Id)
            .Take(HistoryLength)
            .Select(e => new SmsCreditEntryDto { Id = e.Id, CreatedAt = e.CreatedAt, Kind = e.Kind.ToString(), Amount = e.Amount, Note = e.Note })
            .ToListAsync(ct);
        return new SmsWalletDto { Credits = credits, Entries = entries };
    }
}
