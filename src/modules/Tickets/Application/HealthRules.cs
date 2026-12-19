namespace Tickets.Application;

/// <summary>
/// EVERY number of the Project health score (FR-7.4, FR-8.3), in one place. Proposed in docs/week-5/PLAN.md Task 1;
/// the owner confirms or adjusts them here (nothing else in the code holds a health number).
/// </summary>
public static class HealthConfig
{
    /// <summary>Score before deductions.</summary>
    public const int Start = 100;

    /// <summary>Slip up to this % costs nothing.</summary>
    public const decimal SlipFreePercent = 10;
    /// <summary>Most the schedule slip can cost.</summary>
    public const int SlipMax = 30;

    /// <summary>A ticket counts once it has been blocked longer than this.</summary>
    public static readonly TimeSpan BlockedLongerThan = TimeSpan.FromDays(3);
    /// <summary>Cost per long-blocked ticket.</summary>
    public const int BlockerEach = 4;
    /// <summary>Most blockers can cost.</summary>
    public const int BlockerMax = 20;

    /// <summary>Reopen rate looks back this many days.</summary>
    public const int ReopenWindowDays = 14;
    /// <summary>Deduction = reopen rate (%) × this.</summary>
    public const decimal ReopenFactor = 0.5m;
    /// <summary>Most reopens can cost.</summary>
    public const int ReopenMax = 20;

    /// <summary>Scope added up to this % costs nothing.</summary>
    public const decimal ScopeFreePercent = 10;
    /// <summary>Deduction = (change − free) ÷ this.</summary>
    public const decimal ScopeDivisor = 2;
    /// <summary>Most scope change can cost.</summary>
    public const int ScopeMax = 25;

    /// <summary>Lowest score of the Healthy band.</summary>
    public const int HealthyFrom = 80;
    /// <summary>Lowest score of the At risk band; below it is Off track.</summary>
    public const int AtRiskFrom = 60;

    /// <summary>With no active sprint, fewer open tickets than this shows "Not enough data yet".</summary>
    public const int MinOpenTicketsWithoutSprint = 5;
}

/// <summary>What the score is computed from (one project, now).</summary>
/// <param name="HasActiveSprint">True when a sprint is running.</param>
/// <param name="OpenTickets">Open (not Done) tickets in the project.</param>
/// <param name="Committed">Work in the active sprint at start (points, or hours if the project uses hours).</param>
/// <param name="IdealRemaining">Ideal remaining work today.</param>
/// <param name="ActualRemaining">Actual remaining work now.</param>
/// <param name="BlockedLong">Open tickets blocked longer than <see cref="HealthConfig.BlockedLongerThan"/>.</param>
/// <param name="Verified">Tickets moved into Done in the window.</param>
/// <param name="Reopened">Tickets moved out of Done in the window.</param>
/// <param name="Added">Work added to the active sprint after it started.</param>
public sealed record HealthInput(
    bool HasActiveSprint, int OpenTickets, decimal Committed, decimal IdealRemaining, decimal ActualRemaining,
    int BlockedLong, int Verified, int Reopened, decimal Added);

/// <summary>One "why" line, e.g. −16: 4 tickets blocked over 3 days.</summary>
/// <param name="Factor">Slip, Blockers, Reopens or Scope (the UI links each to its filtered list).</param>
/// <param name="Points">Points taken off (positive).</param>
/// <param name="Text">Plain-language reason.</param>
public sealed record HealthLine(string Factor, int Points, string Text);

/// <summary>The score; Score null = "Not enough data yet".</summary>
/// <param name="Score">0 to 100, or null.</param>
/// <param name="Band">Healthy, At risk, Off track, or NoData.</param>
/// <param name="Lines">Every deduction above 0.</param>
public sealed record HealthResult(int? Score, string Band, IReadOnlyList<HealthLine> Lines);

/// <summary>Rule-based, explainable health score. Pure: unit-tested with the plan's table.</summary>
public static class HealthScore
{
    /// <summary>Band name for "Not enough data yet".</summary>
    public const string NoData = "NoData";

    /// <summary>100 − deductions (each capped), never below 0.</summary>
    /// <param name="i">The inputs.</param>
    public static HealthResult Compute(HealthInput i)
    {
        if (!i.HasActiveSprint && i.OpenTickets < HealthConfig.MinOpenTicketsWithoutSprint)
        {
            return new HealthResult(null, NoData, []);
        }

        var lines = new List<HealthLine>();
        if (i.HasActiveSprint && i.Committed > 0)
        {
            var slip = (i.ActualRemaining - i.IdealRemaining) / i.Committed * 100;
            Add(lines, "Slip", Clamp(Round(slip - HealthConfig.SlipFreePercent), HealthConfig.SlipMax),
                $"sprint is {Round(slip)}% behind the ideal line");
            var change = i.Added / i.Committed * 100;
            Add(lines, "Scope", Clamp(Round((change - HealthConfig.ScopeFreePercent) / HealthConfig.ScopeDivisor), HealthConfig.ScopeMax),
                $"scope grew {Round(change)}% after the sprint started");
        }

        Add(lines, "Blockers", Math.Min(i.BlockedLong * HealthConfig.BlockerEach, HealthConfig.BlockerMax),
            $"{i.BlockedLong} {(i.BlockedLong == 1 ? "ticket" : "tickets")} blocked over {HealthConfig.BlockedLongerThan.Days} days");
        if (i.Verified > 0)
        {
            var rate = (decimal)i.Reopened / i.Verified * 100;
            Add(lines, "Reopens", Clamp(Round(rate * HealthConfig.ReopenFactor), HealthConfig.ReopenMax),
                $"{i.Reopened} of {i.Verified} verified tickets reopened in {HealthConfig.ReopenWindowDays} days");
        }

        var score = Math.Max(0, HealthConfig.Start - lines.Sum(l => l.Points));
        return new HealthResult(score, Band(score), lines);
    }

    /// <summary>Healthy, At risk or Off track.</summary>
    /// <param name="score">0 to 100.</param>
    public static string Band(int score) =>
        score >= HealthConfig.HealthyFrom ? "Healthy" : score >= HealthConfig.AtRiskFrom ? "At risk" : "Off track";

    /// <summary>Keeps lines that take something off.</summary>
    private static void Add(List<HealthLine> lines, string factor, int points, string text)
    {
        if (points > 0)
        {
            lines.Add(new HealthLine(factor, points, text));
        }
    }

    /// <summary>Rounds half away from zero ("rounded" in the plan).</summary>
    private static int Round(decimal v) => (int)Math.Round(v, MidpointRounding.AwayFromZero);

    /// <summary>Between 0 and max.</summary>
    private static int Clamp(int v, int max) => Math.Clamp(v, 0, max);
}
