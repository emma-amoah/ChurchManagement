using Xunit;
using ChurchManagement.Api.Helpers;

namespace ChurchManagement.Tests;

public class GivingTimelineTests
{
    private static DateOnly D(int month, int day) => new(2026, month, day);

    [Fact]
    public void Short_range_is_daily_and_fills_empty_days_with_zero()
    {
        var result = GivingTimelineBuilder.Build(D(11, 1), D(11, 7), [(D(11, 2), 50m), (D(11, 4), 20m)]);

        Assert.Equal("day", result.Bucket);
        Assert.Equal(7, result.Points.Count);
        Assert.Equal(50m, result.Points.Single(p => p.Date == D(11, 2)).Total);
        Assert.Equal(0m, result.Points.Single(p => p.Date == D(11, 3)).Total);
    }

    [Fact]
    public void Long_range_is_weekly_starting_on_monday_and_adds_up_the_days()
    {
        // 2026-11-02 is a Monday. Sunday the 8th is the same week; Monday the 9th starts the next one.
        var result = GivingTimelineBuilder.Build(D(10, 1), D(11, 30),
            [(D(11, 2), 100m), (D(11, 8), 40m), (D(11, 9), 10m)]);

        Assert.Equal("week", result.Bucket);
        Assert.All(result.Points, p => Assert.Equal(DayOfWeek.Monday, p.Date.DayOfWeek));
        Assert.Equal(140m, result.Points.Single(p => p.Date == D(11, 2)).Total);
        Assert.Equal(10m, result.Points.Single(p => p.Date == D(11, 9)).Total);
    }

    [Fact]
    public void Weeks_are_continuous_and_the_total_matches_the_days()
    {
        var days = new List<(DateOnly, decimal)> { (D(9, 6), 30m), (D(10, 18), 70m), (D(11, 22), 5m) };
        var result = GivingTimelineBuilder.Build(D(9, 1), D(11, 24), days);

        Assert.Equal(105m, result.Points.Sum(p => p.Total));
        for (var i = 1; i < result.Points.Count; i++)
            Assert.Equal(7, result.Points[i].Date.DayNumber - result.Points[i - 1].Date.DayNumber);
    }

    [Fact]
    public void A_range_of_exactly_31_days_is_still_daily()
    {
        Assert.Equal("day", GivingTimelineBuilder.Build(D(10, 1), D(10, 31), []).Bucket);
        Assert.Equal("week", GivingTimelineBuilder.Build(D(10, 1), D(11, 1), []).Bucket);
    }
}
