using ChurchManagement.Api.Data;
using ChurchManagement.Api.Dtos;
using ChurchManagement.Api.Helpers;
using ChurchManagement.Api.Models;
using ChurchManagement.Api.Services.Sms;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace ChurchManagement.Api.Services.Platform;

public interface IPlatformSmsService
{
    Task<PlatformSmsDto> GetAsync(CancellationToken ct);
}

public class PlatformSmsService(AppDbContext db, ISmsBalanceReader balance, IOptions<SmsOptions> options, TimeProvider time) : IPlatformSmsService
{
    public async Task<PlatformSmsDto> GetAsync(CancellationToken ct)
    {
        var now = time.GetUtcNow().UtcDateTime;
        var monthStart = new DateTime(now.Year, now.Month, 1, 0, 0, 0, DateTimeKind.Utc);

        // The platform administrator has no church selected, so read every church's texts with the filters off (deleted rows left out)
        var used = await db.SmsRecipients.IgnoreQueryFilters().AsNoTracking()
            .Where(r => !r.IsDeleted && r.CreatedAt >= monthStart && r.Status != SmsRecipientStatus.Failed)
            .GroupBy(r => r.TenantId)
            .Select(g => new { TenantId = g.Key, Parts = g.Sum(r => r.Segments) })
            .ToDictionaryAsync(x => x.TenantId, x => x.Parts, ct);

        var churches = await db.Tenants.AsNoTracking()
            .Select(t => new
            {
                t.Id, t.Name, PlanName = t.Plan.Name, Limit = t.Plan.MonthlySmsLimit,
                t.SmsSenderId, t.SmsSenderApproved, t.Plan.AllowCustomSenderId
            })
            .ToListAsync(ct);

        var rows = churches
            .Select(c => new ChurchSmsUsageDto
            {
                Id = c.Id,
                Name = c.Name,
                PlanName = c.PlanName,
                Used = used.GetValueOrDefault(c.Id),
                Limit = c.Limit,
                SenderId = c is { SmsSenderApproved: true, AllowCustomSenderId: true } && !string.IsNullOrWhiteSpace(c.SmsSenderId) ? c.SmsSenderId : null
            })
            .OrderByDescending(r => r.Used).ThenBy(r => r.Name)
            .ToList();

        var o = options.Value;
        var configured = o.IsConfigured;
        var reading = configured ? await balance.GetAsync(ct) : new SmsBalance(null, null, "Text messaging is not set up.");

        return new PlatformSmsDto
        {
            ProviderConfigured = configured,
            ProviderBalance = reading.Balance,
            ProviderBonus = reading.Bonus,
            BalanceError = reading.Error,
            LowBalanceWarning = o.LowBalanceWarning,
            IsLow = reading.Balance is { } b && b <= o.LowBalanceWarning,
            TotalUsedThisMonth = rows.Sum(r => r.Used),
            Churches = rows
        };
    }
}
