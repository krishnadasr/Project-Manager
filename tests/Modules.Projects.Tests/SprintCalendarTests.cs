using Projects.Domain;

namespace Modules.Projects.Tests;

/// <summary>Week-3 required sprint-date smoke tests (docs/week-3/PLAN.md, "Required tests"). The rest are in TEST-PLAN.md.</summary>
public sealed class SprintCalendarTests
{
    private static readonly DayOfWeek[] MonToFri = [DayOfWeek.Monday, DayOfWeek.Tuesday, DayOfWeek.Wednesday, DayOfWeek.Thursday, DayOfWeek.Friday];

    [Fact]
    public void Main_three_weeks_from_Wed_6_Jan_2027_ends_Tue_26_Jan_with_15_working_days()
    {
        var start = new DateOnly(2027, 1, 6);
        var end = SprintCalendar.End(start, 3 * 7);

        Assert.Equal(new DateOnly(2027, 1, 26), end);
        Assert.Equal(DayOfWeek.Tuesday, end.DayOfWeek);
        Assert.Equal(15, SprintCalendar.WorkingDayCount(start, end, MonToFri, []));
    }

    [Fact]
    public void Edge_same_sprint_with_holiday_on_26_Jan_2027_still_ends_26_Jan_with_14_working_days()
    {
        var start = new DateOnly(2027, 1, 6);
        var end = SprintCalendar.End(start, 3 * 7);

        Assert.Equal(new DateOnly(2027, 1, 26), end);
        Assert.Equal(14, SprintCalendar.WorkingDayCount(start, end, MonToFri, [new DateOnly(2027, 1, 26)]));
    }
}
