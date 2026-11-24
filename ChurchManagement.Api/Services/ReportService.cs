using System.Data;
using ChurchManagement.Api.Data;
using ChurchManagement.Api.Dtos;
using ChurchManagement.Api.Helpers;
using ChurchManagement.Api.Services.Tenancy;
using Microsoft.Data.SqlClient;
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

// Calls the stored procedures (sql/procedures/*.sql, installed at start-up; see docs/MULTI-TENANT.md). Parameters are always real SqlParameters, never string-built SQL.
// Each procedure returns exactly one result set; the row classes below match its columns by name.
public class ReportService(AppDbContext db, TimeProvider time, ITenantContext tenant) : IReportService
{
    // Every report procedure is for one church. The id comes from the signed-in user's token, never from the request.
    private SqlParameter TenantParam() => new("@TenantId", SqlDbType.UniqueIdentifier) { Value = tenant.Require() };

    private const int MaxRangeDays = 366;
    private const int MaxTrendMonths = 12;

    private DateOnly Today => DateOnly.FromDateTime(time.GetUtcNow().UtcDateTime);

    public async Task<DashboardDto> DashboardAsync(CancellationToken ct)
    {
        var rows = await db.Database
            .SqlQueryRaw<DashboardRow>("EXEC dbo.usp_GetDashboardStatistics @TenantId, @Today", TenantParam(), DateParam("@Today", Today))
            .ToListAsync(ct);
        var r = rows.Single();

        return new DashboardDto
        {
            ActiveMembers = r.ActiveMembers,
            Visitors = r.Visitors,
            Households = r.Households,
            ActiveMinistries = r.ActiveMinistries,
            VolunteersServing = r.VolunteersServing,
            GatheringsLast30Days = r.GatheringsLast30Days,
            AverageSundayAttendance = r.AverageSundayAttendance,
            GivingThisMonth = r.GivingThisMonth,
            GivingLastMonth = r.GivingLastMonth
        };
    }

    public async Task<AttendanceSummaryDto> AttendanceSummaryAsync(DateRangeQuery range, CancellationToken ct)
    {
        var (from, to) = ResolveRange(range);
        var rows = await db.Database
            .SqlQueryRaw<AttendanceRow>("EXEC dbo.usp_GetAttendanceSummary @TenantId, @From, @To",
                TenantParam(), DateParam("@From", from), DateParam("@To", to))
            .ToListAsync(ct);

        var total = rows.Sum(r => r.TotalAttendance);
        return new AttendanceSummaryDto
        {
            From = from,
            To = to,
            Gatherings = rows.Select(r => new AttendanceSummaryRowDto
            {
                GatheringId = r.GatheringId,
                Title = r.Title,
                Type = r.Type,
                Date = r.Date,
                MemberAttendance = r.MemberAttendance,
                Visitors = r.Visitors,
                TotalAttendance = r.TotalAttendance
            }).ToList(),
            TotalAttendance = total,
            AverageAttendance = rows.Count == 0 ? 0 : Math.Round((decimal)total / rows.Count, 1)
        };
    }

    public async Task<GivingSummaryDto> GivingSummaryAsync(DateRangeQuery range, CancellationToken ct)
    {
        var (from, to) = ResolveRange(range);
        var rows = await db.Database
            .SqlQueryRaw<GivingRow>("EXEC dbo.usp_GetGivingSummary @TenantId, @From, @To",
                TenantParam(), DateParam("@From", from), DateParam("@To", to))
            .ToListAsync(ct);

        return new GivingSummaryDto
        {
            From = from,
            To = to,
            Types = rows.Select(r => new GivingSummaryRowDto
            {
                GivingTypeId = r.GivingTypeId,
                GivingType = r.GivingType,
                RecordCount = r.RecordCount,
                TotalAmount = r.TotalAmount,
                DistinctGivers = r.DistinctGivers
            }).ToList(),
            GrandTotal = rows.Sum(r => r.TotalAmount)
        };
    }

    public async Task<GivingTimelineDto> GivingTimelineAsync(DateRangeQuery range, CancellationToken ct)
    {
        var (from, to) = ResolveRange(range);
        var rows = await db.Database
            .SqlQueryRaw<GivingDayRow>("EXEC dbo.usp_GetGivingByDay @TenantId, @From, @To",
                TenantParam(), DateParam("@From", from), DateParam("@To", to))
            .ToListAsync(ct);

        return GivingTimelineBuilder.Build(from, to, rows.Select(r => (r.Day, r.Total)).ToList());
    }

    public async Task<TrendsDto> TrendsAsync(int months, CancellationToken ct)
    {
        if (months is < 1 or > MaxTrendMonths)
            throw new BadRequestException($"'months' must be between 1 and {MaxTrendMonths}.");

        var rows = await db.Database
            .SqlQueryRaw<TrendRow>("EXEC dbo.usp_GetMonthlyTrends @TenantId, @Months, @Today",
                TenantParam(), new SqlParameter("@Months", SqlDbType.Int) { Value = months }, DateParam("@Today", Today))
            .ToListAsync(ct);

        return new TrendsDto
        {
            Months = months,
            Points = rows.Select(r => new MonthlyTrendPointDto
            {
                Month = r.MonthStart,
                ActiveMembers = r.ActiveMembers,
                Visitors = r.Visitors,
                Households = r.Households,
                ActiveMinistries = r.ActiveMinistries,
                Giving = r.Giving,
                Contributions = r.Contributions
            }).ToList()
        };
    }
    public async Task<PurgeTokensResult> PurgeTokensAsync(int retainDays, CancellationToken ct)
    {
        // A scalar result must come back as a column named "Value" for SqlQueryRaw<int>.
        var rows = await db.Database
            .SqlQueryRaw<int>("EXEC dbo.usp_PurgeExpiredRefreshTokens @RetainDays",
                new SqlParameter("@RetainDays", SqlDbType.Int) { Value = retainDays })
            .ToListAsync(ct);

        return new PurgeTokensResult { Deleted = rows.Single(), RetainDays = retainDays };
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

    private static SqlParameter DateParam(string name, DateOnly value) =>
        new(name, SqlDbType.Date) { Value = value.ToDateTime(TimeOnly.MinValue) };

    internal sealed class DashboardRow
    {
        public int ActiveMembers { get; set; }
        public int Visitors { get; set; }
        public int Households { get; set; }
        public int ActiveMinistries { get; set; }
        public int VolunteersServing { get; set; }
        public int GatheringsLast30Days { get; set; }
        [Precision(18, 1)] public decimal AverageSundayAttendance { get; set; }
        [Precision(18, 2)] public decimal GivingThisMonth { get; set; }
        [Precision(18, 2)] public decimal GivingLastMonth { get; set; }
    }

    internal sealed class AttendanceRow
    {
        public Guid GatheringId { get; set; }
        public string Title { get; set; } = string.Empty;
        public string Type { get; set; } = string.Empty;
        public DateOnly Date { get; set; }
        public int MemberAttendance { get; set; }
        public int Visitors { get; set; }
        public int TotalAttendance { get; set; }
    }

    internal sealed class TrendRow
    {
        public DateOnly MonthStart { get; set; }
        public int ActiveMembers { get; set; }
        public int Visitors { get; set; }
        public int Households { get; set; }
        public int ActiveMinistries { get; set; }
        public decimal Giving { get; set; }
        public int Contributions { get; set; }
    }

    internal sealed class GivingDayRow
    {
        public DateOnly Day { get; set; }
        [Precision(18, 2)] public decimal Total { get; set; }
    }

    internal sealed class GivingRow
    {
        public Guid GivingTypeId { get; set; }
        public string GivingType { get; set; } = string.Empty;
        public int RecordCount { get; set; }
        [Precision(18, 2)] public decimal TotalAmount { get; set; }
        public int DistinctGivers { get; set; }
    }
}