namespace Platform;

/// <summary>Calendar "today" from the injected clock. Never the UTC date: a team in India is a day ahead of UTC from 18:30 UTC.</summary>
public static class Dates
{
    /// <summary>The calendar date in an IANA time zone (UTC when the id is unknown).</summary>
    /// <param name="now">The instant.</param>
    /// <param name="timeZone">Time zone id.</param>
    public static DateOnly DateIn(DateTimeOffset now, string timeZone) =>
        DateOnly.FromDateTime(TimeZoneInfo.TryFindSystemTimeZoneById(timeZone, out var tz) ? TimeZoneInfo.ConvertTime(now, tz).DateTime : now.UtcDateTime);

    /// <summary>Today in the time zone.</summary>
    /// <param name="time">The clock.</param>
    /// <param name="timeZone">Time zone id.</param>
    public static DateOnly TodayIn(this TimeProvider time, string timeZone) => DateIn(time.GetUtcNow(), timeZone);

    /// <summary>The browser's local date when it is within a day of UTC (every real zone is), else today in <paramref name="timeZone"/>.</summary>
    /// <param name="time">The clock.</param>
    /// <param name="local">The date the browser sent, if any.</param>
    /// <param name="timeZone">Fallback zone (the user's or the project's).</param>
    public static DateOnly Today(this TimeProvider time, DateOnly? local, string timeZone)
    {
        var utc = DateOnly.FromDateTime(time.GetUtcNow().UtcDateTime);
        return local is { } d && Math.Abs(d.DayNumber - utc.DayNumber) <= 1 ? d : time.TodayIn(timeZone);
    }
}
