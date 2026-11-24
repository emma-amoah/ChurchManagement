using ChurchManagement.Api.Dtos;

namespace ChurchManagement.Api.Helpers;

/// <summary>
/// Turns per-day giving totals into the points of the chart: one point per day for short ranges, one per week
/// (Monday to Sunday) for long ones. Days and weeks with no gifts are included as 0 so the time axis has no gaps.
/// </summary>
public static class GivingTimelineBuilder
{
    // Up to this many days the chart shows each day; longer ranges are grouped by week
    public const int MaxDailyDays = 31;

    public static GivingTimelineDto Build(DateOnly from, DateOnly to, IReadOnlyList<(DateOnly Day, decimal Total)> days)
    {
        var daily = (to.DayNumber - from.DayNumber) + 1 <= MaxDailyDays;
        var totals = new Dictionary<DateOnly, decimal>();

        foreach (var (day, total) in days)
        {
            var key = daily ? day : WeekStart(day);
            totals[key] = totals.GetValueOrDefault(key) + total;
        }

        var points = new List<GivingTimelinePointDto>();
        var step = daily ? 1 : 7;
        for (var d = daily ? from : WeekStart(from); d <= to; d = d.AddDays(step))
            points.Add(new GivingTimelinePointDto { Date = d, Total = totals.GetValueOrDefault(d) });

        return new GivingTimelineDto { Bucket = daily ? "day" : "week", Points = points };
    }

    // Monday of the week that contains the date
    public static DateOnly WeekStart(DateOnly date) => date.AddDays(-(((int)date.DayOfWeek + 6) % 7));
}
