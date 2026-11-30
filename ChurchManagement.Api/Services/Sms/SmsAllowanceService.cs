using ChurchManagement.Api.Data;
using ChurchManagement.Api.Helpers;
using ChurchManagement.Api.Models;
using ChurchManagement.Api.Services.Tenancy;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace ChurchManagement.Api.Services.Sms;

// What the current church may send: under which sender ID, and how much of its monthly limit is left.
public sealed record SmsAllowance(string SenderId, bool UsingDefaultSender, int? MonthlyLimit, int UsedThisMonth, int WalletCredits = 0)
{
    public int? Remaining => MonthlyLimit is { } limit ? Math.Max(0, limit - UsedThisMonth) : null;

    // Can this many message parts be sent now? The plan's monthly texts go first, prepaid credit covers the rest.
    public bool Covers(int parts) => Remaining is not { } left || parts <= left + WalletCredits;

    // How many of these parts come out of the prepaid credit (none when there is no monthly limit or the plan covers them)
    public int FromWallet(int parts) => Remaining is { } left ? Math.Max(0, parts - left) : 0;
}

public interface ISmsAllowanceService
{
    Task<SmsAllowance> GetAsync(CancellationToken ct);
}

public class SmsAllowanceService(AppDbContext db, IOptions<SmsOptions> options, ITenantContext tenant, TimeProvider time) : ISmsAllowanceService
{
    public async Task<SmsAllowance> GetAsync(CancellationToken ct)
    {
        var defaultSender = options.Value.SenderId?.Trim() ?? string.Empty;
        if (!tenant.HasTenant) return new SmsAllowance(defaultSender, true, null, 0);

        var church = await db.Tenants.AsNoTracking()
            .Where(t => t.Id == tenant.TenantId)
            .Select(t => new { t.SmsSenderId, t.SmsSenderApproved, t.Plan.AllowCustomSenderId, t.Plan.MonthlySmsLimit, t.SmsCredits })
            .FirstOrDefaultAsync(ct);

        // The church's own sender ID counts only when the provider approved it AND the plan still includes it
        var own = church is { SmsSenderApproved: true, AllowCustomSenderId: true } && !string.IsNullOrWhiteSpace(church.SmsSenderId)
            ? church.SmsSenderId.Trim()
            : null;

        var now = time.GetUtcNow().UtcDateTime;
        var monthStart = new DateTime(now.Year, now.Month, 1, 0, 0, 0, DateTimeKind.Utc);
        var used = await db.SmsRecipients.AsNoTracking()
            .Where(r => r.CreatedAt >= monthStart && r.Status != SmsRecipientStatus.Failed) // failed texts were never delivered
            .SumAsync(r => (int?)r.Segments, ct) ?? 0;

        return new SmsAllowance(own ?? defaultSender, own is null, church?.MonthlySmsLimit, used, church?.SmsCredits ?? 0);
    }
}
