namespace Projects.Domain;

/// <summary>Sprint date maths (FR-5.5): end dates, working days, ideal burndown. Pure, so it is unit-tested directly.</summary>
public static class SprintCalendar
{
    /// <summary>Shortest custom sprint in days.</summary>
    public const int MinDays = 3;
    /// <summary>Longest custom sprint in days.</summary>
    public const int MaxDays = 42;

    /// <summary>True for a sprint length the settings allow (3 to 42 days).</summary>
    /// <param name="days">Length in calendar days.</param>
    public static bool IsValidLength(int days) => days is >= MinDays and <= MaxDays;

    /// <summary>Last day of a sprint (inclusive): a 3-week sprint from Wed 6 Jan ends Tue 26 Jan.</summary>
    /// <param name="start">First day.</param>
    /// <param name="lengthDays">Length in calendar days.</param>
    public static DateOnly End(DateOnly start, int lengthDays) => start.AddDays(lengthDays - 1);

    /// <summary>Working dates from start to end (inclusive), skipping non-working weekdays and holidays.</summary>
    /// <param name="start">First day.</param>
    /// <param name="end">Last day (inclusive).</param>
    /// <param name="workingDays">Working weekdays.</param>
    /// <param name="holidays">Days off.</param>
    public static IEnumerable<DateOnly> WorkingDates(DateOnly start, DateOnly end, IEnumerable<DayOfWeek> workingDays, IEnumerable<DateOnly> holidays)
    {
        var days = workingDays.ToHashSet();
        var off = holidays.ToHashSet();
        for (var d = start; d <= end; d = d.AddDays(1))
        {
            if (days.Contains(d.DayOfWeek) && !off.Contains(d))
            {
                yield return d;
            }
        }
    }

    /// <summary>Number of working days from start to end (inclusive).</summary>
    /// <param name="start">First day.</param>
    /// <param name="end">Last day (inclusive).</param>
    /// <param name="workingDays">Working weekdays.</param>
    /// <param name="holidays">Days off.</param>
    public static int WorkingDayCount(DateOnly start, DateOnly end, IEnumerable<DayOfWeek> workingDays, IEnumerable<DateOnly> holidays) =>
        WorkingDates(start, end, workingDays, holidays).Count();

    /// <summary>The first <paramref name="startDay"/> on or after <paramref name="from"/>.</summary>
    /// <param name="from">Earliest date.</param>
    /// <param name="startDay">Weekday sprints start on.</param>
    public static DateOnly NextStart(DateOnly from, DayOfWeek startDay) => from.AddDays(((int)startDay - (int)from.DayOfWeek + 7) % 7);

    /// <summary>Sprint name from the pattern: "Sprint {n}" + 5 = "Sprint 5".</summary>
    /// <param name="pattern">Name pattern.</param>
    /// <param name="number">Sprint number in the project.</param>
    public static string Name(string pattern, int number) => pattern.Replace("{n}", number.ToString(System.Globalization.CultureInfo.InvariantCulture));

    /// <summary>Ideal remaining work at the END of each calendar day: drops evenly per working day, flat on days off.</summary>
    /// <param name="total">Committed work at the start.</param>
    /// <param name="start">First day.</param>
    /// <param name="end">Last day (inclusive).</param>
    /// <param name="workingDays">Working weekdays.</param>
    /// <param name="holidays">Days off.</param>
    public static IReadOnlyList<(DateOnly Day, decimal Remaining)> Ideal(decimal total, DateOnly start, DateOnly end, IEnumerable<DayOfWeek> workingDays, IEnumerable<DateOnly> holidays)
    {
        var working = WorkingDates(start, end, workingDays, holidays).ToHashSet();
        var perDay = working.Count == 0 ? total : total / working.Count;
        var left = total;
        var result = new List<(DateOnly, decimal)>();
        for (var d = start; d <= end; d = d.AddDays(1))
        {
            if (working.Contains(d))
            {
                left = Math.Max(0, left - perDay);
            }

            result.Add((d, Math.Round(left, 2)));
        }

        return result;
    }
}

/// <summary>Point values each scale allows; values off the scale are kept and flagged (FR-3.8).</summary>
public static class PointScales
{
    /// <summary>Allowed values for the scale.</summary>
    /// <param name="scale">The project's point scale.</param>
    public static decimal[] Values(PointScale scale) => scale switch
    {
        PointScale.Linear => [1, 2, 3, 4, 5, 6, 7, 8, 9, 10],
        PointScale.TShirt => [1, 2, 3, 5, 8],
        _ => [1, 2, 3, 5, 8, 13],
    };

    /// <summary>True when points are set and not a value of the scale.</summary>
    /// <param name="scale">The project's point scale.</param>
    /// <param name="points">A ticket's points.</param>
    public static bool IsOffScale(PointScale scale, decimal? points) => points is { } p && !Values(scale).Contains(p);
}
