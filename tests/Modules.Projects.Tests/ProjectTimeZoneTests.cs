using Projects.Domain;

namespace Modules.Projects.Tests;

/// <summary>Week 4 Task 0: a project day starts in the project's time zone, not UTC (values from Intl.DateTimeFormat).</summary>
public sealed class ProjectTimeZoneTests
{
    private static readonly DateTimeOffset LateEveningUtc = new(2026, 12, 19, 20, 0, 0, TimeSpan.Zero);

    [Fact]
    public void Kolkata_is_already_the_next_day_at_20_00_UTC() =>
        Assert.Equal(new DateOnly(2026, 12, 20), Project.TodayIn("Asia/Kolkata", LateEveningUtc));

    [Fact]
    public void Unknown_zone_falls_back_to_the_UTC_date_and_is_rejected_as_a_setting()
    {
        Assert.Equal(new DateOnly(2026, 12, 19), Project.TodayIn("Mars/Olympus", LateEveningUtc));
        Assert.False(Project.IsValidTimeZone("Mars/Olympus"));
        Assert.True(Project.IsValidTimeZone(Project.DefaultTimeZone));
    }
}
