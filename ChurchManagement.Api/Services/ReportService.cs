using ChurchManagement.Api.Data;
using ChurchManagement.Api.Dtos;
using ChurchManagement.Api.Helpers;
using ChurchManagement.Api.Models;
using ChurchManagement.Api.Models.Entities;
using ChurchManagement.Api.Services.Tenancy;
using Microsoft.EntityFrameworkCore;

namespace ChurchManagement.Api.Services;

public interface IReportService
{
    Task<DashboardDto> DashboardAsync(CancellationToken ct);
    Task<AttendanceSummaryDto> AttendanceSummaryAsync(DateRangeQuery range, CancellationToken ct);
    Task<GivingSummaryDto> GivingSummaryAsync(DateRangeQuery range, CancellationToken ct);
    Task<GivingTimelineDto> GivingTimelineAsync(DateRangeQuery range, CancellationToken ct);
    Task<PurgeTokensResult> PurgeTokensAsync(int retainDays, CancellationToken ct);
    Task<TrendsDto> TrendsAsync(int months, CancellationToken ct);
}

// Postgres copy: the SQL Server version of this service called hand-written T-SQL stored procedures
// (sql/procedures/*.sql, dropped in this copy — see NOTES-POSTGRES.md). Stored procedures don't move
// between providers, so every report is rewritten here as LINQ against the EF model instead: slower on
// paper (several round trips instead of one), but portable and testable, which is what the original
// handoff note for this migration recommended doing first anyway. NOT measured against real data volumes.
public class ReportService(AppDbContext db, TimeProvider time, ITenantContext tenant) : IReportService
{
    private const int MaxRangeDays = 366;
    private const int MaxTrendMonths = 12;

    private Guid TenantId => tenant.Require();
    private DateOnly Today => DateOnly.FromDateTime(time.GetUtcNow().UtcDateTime);

    public async Task<DashboardDto> DashboardAsync(CancellationToken ct)
    {
        var tenantId = TenantId;
        var today = Today;
        var monthStart = new DateOnly(today.Year, today.Month, 1);
        var prevMonthStart = monthStart.AddMonths(-1);
        var last30Days = today.AddDays(-30);
        var last8Weeks = today.AddDays(-56);

        var activeMembers = await db.Members.CountAsync(m => m.TenantId == tenantId && m.MembershipStatus == MembershipStatus.Active, ct);
        var visitors = await db.Members.CountAsync(m => m.TenantId == tenantId && m.MembershipStatus == MembershipStatus.Visitor, ct);
        var households = await db.Households.CountAsync(h => h.TenantId == tenantId, ct);
        var activeMinistries = await db.Ministries.CountAsync(m => m.TenantId == tenantId && m.IsActive, ct);

        var volunteersServing = await db.MinistryMembers
            .Where(mm => mm.TenantId == tenantId && mm.LeftOn == null && mm.Ministry.IsActive)
            .Select(mm => mm.MemberId)
            .Distinct()
            .CountAsync(ct);

        var gatheringsLast30Days = await db.Gatherings
            .CountAsync(g => g.TenantId == tenantId && g.Date >= last30Days && g.Date <= today, ct);

        var sundayTotals = await db.Gatherings
            .Where(g => g.TenantId == tenantId && g.Type == GatheringType.SundayService && g.Date >= last8Weeks && g.Date <= today)
            .Select(g => db.AttendanceRecords.Count(a => a.GatheringId == g.Id) + g.VisitorCount)
            .ToListAsync(ct);
        var averageSundayAttendance = sundayTotals.Count == 0 ? 0m : Math.Round(sundayTotals.Average(), 1);

        var givingThisMonth = await db.GivingRecords
            .Where(r => r.TenantId == tenantId && r.GivenOn >= monthStart && r.GivenOn <= today)
            .SumAsync(r => (decimal?)r.Amount, ct) ?? 0m;
        var givingLastMonth = await db.GivingRecords
            .Where(r => r.TenantId == tenantId && r.GivenOn >= prevMonthStart && r.GivenOn < monthStart)
            .SumAsync(r => (decimal?)r.Amount, ct) ?? 0m;

        return new DashboardDto
        {
            ActiveMembers = activeMembers,
            Visitors = visitors,
            Households = households,
            ActiveMinistries = activeMinistries,
            VolunteersServing = volunteersServing,
            GatheringsLast30Days = gatheringsLast30Days,
            AverageSundayAttendance = averageSundayAttendance,
            GivingThisMonth = givingThisMonth,
            GivingLastMonth = givingLastMonth
        };
    }

    public async Task<AttendanceSummaryDto> AttendanceSummaryAsync(DateRangeQuery range, CancellationToken ct)
    {
        var (from, to) = ResolveRange(range);
        var tenantId = TenantId;

        var rows = await db.Gatherings
            .Where(g => g.TenantId == tenantId && g.Date >= from && g.Date <= to)
            .OrderBy(g => g.Date).ThenBy(g => g.Title)
            .Select(g => new AttendanceSummaryRowDto
            {
                GatheringId = g.Id,
                Title = g.Title,
                Type = g.Type.ToString(),
                Date = g.Date,
                MemberAttendance = db.AttendanceRecords.Count(a => a.GatheringId == g.Id),
                Visitors = g.VisitorCount,
                TotalAttendance = db.AttendanceRecords.Count(a => a.GatheringId == g.Id) + g.VisitorCount
            })
            .ToListAsync(ct);

        var total = rows.Sum(r => r.TotalAttendance);
        return new AttendanceSummaryDto
        {
            From = from,
            To = to,
            Gatherings = rows,
            TotalAttendance = total,
            AverageAttendance = rows.Count == 0 ? 0 : Math.Round((decimal)total / rows.Count, 1)
        };
    }

    public async Task<GivingSummaryDto> GivingSummaryAsync(DateRangeQuery range, CancellationToken ct)
    {
        var (from, to) = ResolveRange(range);
        var tenantId = TenantId;

        var rows = await db.GivingTypes
            .Where(t => t.TenantId == tenantId)
            .Select(t => new GivingSummaryRowDto
            {
                GivingTypeId = t.Id,
                GivingType = t.Name,
                RecordCount = db.GivingRecords.Count(r => r.GivingTypeId == t.Id && r.TenantId == tenantId && r.GivenOn >= from && r.GivenOn <= to),
                TotalAmount = db.GivingRecords.Where(r => r.GivingTypeId == t.Id && r.TenantId == tenantId && r.GivenOn >= from && r.GivenOn <= to).Sum(r => (decimal?)r.Amount) ?? 0m,
                DistinctGivers = db.GivingRecords.Where(r => r.GivingTypeId == t.Id && r.TenantId == tenantId && r.GivenOn >= from && r.GivenOn <= to).Select(r => r.MemberId).Distinct().Count()
            })
            .OrderByDescending(r => r.TotalAmount).ThenBy(r => r.GivingType)
            .ToListAsync(ct);

        return new GivingSummaryDto { From = from, To = to, Types = rows, GrandTotal = rows.Sum(r => r.TotalAmount) };
    }

    public async Task<GivingTimelineDto> GivingTimelineAsync(DateRangeQuery range, CancellationToken ct)
    {
        var (from, to) = ResolveRange(range);
        var tenantId = TenantId;

        var rows = await db.GivingRecords
            .Where(r => r.TenantId == tenantId && r.GivenOn >= from && r.GivenOn <= to)
            .GroupBy(r => r.GivenOn)
            .Select(g => new { Day = g.Key, Total = g.Sum(r => r.Amount) })
            .OrderBy(g => g.Day)
            .ToListAsync(ct);

        return GivingTimelineBuilder.Build(from, to, rows.Select(r => (r.Day, r.Total)).ToList());
    }

    // The original stored procedure found, per member, their status at the end of each month by walking
    // MembershipStatusHistory. Doing that per member in the database is one query per member; instead this
    // loads each church's (small) history table once and works it out in memory.
    public async Task<TrendsDto> TrendsAsync(int months, CancellationToken ct)
    {
        if (months is < 1 or > MaxTrendMonths)
            throw new BadRequestException($"'months' must be between 1 and {MaxTrendMonths}.");

        var tenantId = TenantId;
        var today = Today;
        var thisMonth = new DateOnly(today.Year, today.Month, 1);
        var first = thisMonth.AddMonths(-(months - 1));

        var monthRanges = Enumerable.Range(0, months)
            .Select(i => first.AddMonths(i))
            .Select(monthStart =>
            {
                var nextMonth = monthStart.AddMonths(1);
                var lastDayOfMonth = nextMonth.AddDays(-1);
                var asOfEnd = (lastDayOfMonth > today ? today : lastDayOfMonth).AddDays(1);
                return (MonthStart: monthStart, NextMonth: nextMonth, AsOfEnd: asOfEnd);
            })
            .ToList();
        var horizon = monthRanges[^1].AsOfEnd;

        var members = await db.Members
            .Where(m => m.TenantId == tenantId && m.CreatedAt < horizon.ToDateTime(TimeOnly.MinValue))
            .Select(m => new { m.Id, m.CreatedAt, m.IsDeleted, m.DeletedAt, m.MembershipStatus })
            .ToListAsync(ct);
        var memberIds = members.Select(m => m.Id).ToList();

        var history = await db.MembershipStatusHistory
            .Where(h => memberIds.Contains(h.MemberId))
            .OrderBy(h => h.ChangedAt).ThenBy(h => h.Id)
            .Select(h => new { h.MemberId, h.ChangedAt, h.FromStatus, h.ToStatus })
            .ToListAsync(ct);
        var historyByMember = history.GroupBy(h => h.MemberId).ToDictionary(g => g.Key, g => g.ToList());

        var points = new List<MonthlyTrendPointDto>();
        foreach (var (monthStart, nextMonth, asOfEnd) in monthRanges)
        {
            var asOfEndDt = asOfEnd.ToDateTime(TimeOnly.MinValue);
            var activeCount = 0;
            var visitorCount = 0;

            foreach (var m in members)
            {
                if (m.CreatedAt >= asOfEndDt) continue;
                if (m.IsDeleted && m.DeletedAt < asOfEndDt) continue;

                MembershipStatus? status = null;
                if (historyByMember.TryGetValue(m.Id, out var lines) && lines.Count > 0)
                {
                    var lastBefore = lines.LastOrDefault(h => h.ChangedAt < asOfEndDt);
                    status = lastBefore?.ToStatus ?? lines[0].FromStatus;
                }
                else
                {
                    status = m.MembershipStatus;
                }

                if (status == MembershipStatus.Active) activeCount++;
                else if (status == MembershipStatus.Visitor) visitorCount++;
            }

            var households = await db.Households.CountAsync(h =>
                h.TenantId == tenantId && h.CreatedAt < asOfEndDt && (!h.IsDeleted || h.DeletedAt >= asOfEndDt), ct);
            var activeMinistries = await db.Ministries.CountAsync(mi =>
                mi.TenantId == tenantId && mi.IsActive && mi.CreatedAt < asOfEndDt && (!mi.IsDeleted || mi.DeletedAt >= asOfEndDt), ct);
            var giving = await db.GivingRecords
                .Where(r => r.TenantId == tenantId && !r.IsDeleted && r.GivenOn >= monthStart && r.GivenOn < nextMonth && r.GivenOn <= today)
                .SumAsync(r => (decimal?)r.Amount, ct) ?? 0m;
            var contributions = await db.GivingRecords
                .CountAsync(r => r.TenantId == tenantId && !r.IsDeleted && r.GivenOn >= monthStart && r.GivenOn < nextMonth && r.GivenOn <= today, ct);

            points.Add(new MonthlyTrendPointDto
            {
                Month = monthStart,
                ActiveMembers = activeCount,
                Visitors = visitorCount,
                Households = households,
                ActiveMinistries = activeMinistries,
                Giving = giving,
                Contributions = contributions
            });
        }

        return new TrendsDto { Months = months, Points = points };
    }

    public async Task<PurgeTokensResult> PurgeTokensAsync(int retainDays, CancellationToken ct)
    {
        var cutoff = time.GetUtcNow().UtcDateTime.AddDays(-retainDays);
        var deleted = await db.RefreshTokens
            .Where(t => t.ExpiresAt < cutoff || (t.RevokedAt != null && t.RevokedAt < cutoff))
            .ExecuteDeleteAsync(ct);

        return new PurgeTokensResult { Deleted = deleted, RetainDays = retainDays };
    }

    private (DateOnly From, DateOnly To) ResolveRange(DateRangeQuery range)
    {
        var to = range.To ?? Today;
        var from = range.From ?? to.AddDays(-90);

        if (from > to) throw new BadRequestException("'from' cannot be after 'to'.");
        if (to.DayNumber - from.DayNumber > MaxRangeDays)
            throw new BadRequestException($"The date range cannot be longer than {MaxRangeDays} days.");
        return (from, to);
    }
}
