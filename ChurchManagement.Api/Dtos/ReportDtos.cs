using System.ComponentModel.DataAnnotations;
using ChurchManagement.Api.Models;

namespace ChurchManagement.Api.Dtos;

public class DashboardDto
{
    public int ActiveMembers { get; set; }
    public int Visitors { get; set; }
    public int Households { get; set; }
    public int ActiveMinistries { get; set; }
    public int VolunteersServing { get; set; }
    public int GatheringsLast30Days { get; set; }
    public decimal AverageSundayAttendance { get; set; }
    public decimal GivingThisMonth { get; set; }
    public decimal GivingLastMonth { get; set; }
    public string Currency { get; set; } = "GHS";
}

public class DateRangeQuery
{
    // Defaults to 90 days before 'to'
    public DateOnly? From { get; set; }

    // Defaults to today
    public DateOnly? To { get; set; }
}

public class AttendanceSummaryRowDto
{
    public Guid GatheringId { get; set; }
    public string Title { get; set; } = string.Empty;
    public string Type { get; set; } = string.Empty;
    public DateOnly Date { get; set; }
    public int MemberAttendance { get; set; }
    public int Visitors { get; set; }
    public int TotalAttendance { get; set; }
}

public class AttendanceSummaryDto
{
    public DateOnly From { get; set; }
    public DateOnly To { get; set; }
    public IReadOnlyList<AttendanceSummaryRowDto> Gatherings { get; set; } = [];
    public int TotalAttendance { get; set; }
    public decimal AverageAttendance { get; set; }
}

public class GivingSummaryRowDto
{
    public Guid GivingTypeId { get; set; }
    public string GivingType { get; set; } = string.Empty;
    public int RecordCount { get; set; }
    public decimal TotalAmount { get; set; }
    public int DistinctGivers { get; set; }
}

public class GivingSummaryDto
{
    public DateOnly From { get; set; }
    public DateOnly To { get; set; }
    public IReadOnlyList<GivingSummaryRowDto> Types { get; set; } = [];
    public decimal GrandTotal { get; set; }
    public string Currency { get; set; } = "GHS";
}

public class GivingTimelinePointDto
{
    // First day of the day or week
    public DateOnly Date { get; set; }
    public decimal Total { get; set; }
}

public class GivingTimelineDto
{
    // "day" for ranges up to 31 days, otherwise "week" (weeks start on Monday)
    public string Bucket { get; set; } = "day";
    public string Currency { get; set; } = "GHS";
    public IReadOnlyList<GivingTimelinePointDto> Points { get; set; } = [];
}

public class MonthlyTrendPointDto
{
    // First day of the month
    public DateOnly Month { get; set; }

    // Counts as they stood at the end of the month (today for the current month)
    public int ActiveMembers { get; set; }
    public int Visitors { get; set; }
    public int Households { get; set; }
    public int ActiveMinistries { get; set; }

    // Totals for the month itself
    public decimal Giving { get; set; }
    public int Contributions { get; set; }
}

// Month-by-month figures for the dashboard's trend lines; oldest month first, the current month last
public class TrendsDto
{
    public int Months { get; set; }
    public IReadOnlyList<MonthlyTrendPointDto> Points { get; set; } = [];
    public string Currency { get; set; } = "GHS";
}

public class PurgeTokensRequest
{
    [Range(7, 365)]
    public int RetainDays { get; set; } = 30;
}

public class PurgeTokensResult
{
    public int Deleted { get; set; }
    public int RetainDays { get; set; }
}
