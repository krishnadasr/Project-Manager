using Platform;
using Projects.Domain;

namespace Tickets.Domain;

/// <summary>When a ticket first started and finished, and how long it sat in each status (FR-7.1). Written by the worker on every status move, read by the charts.</summary>
public sealed class TicketFlow : IOrgScoped
{
    /// <summary>The ticket.</summary>
    public Guid TicketId { get; init; }

    /// <inheritdoc />
    public Guid OrgId { get; set; }

    /// <summary>First move into an in-progress status; null when it never started.</summary>
    public DateTimeOffset? StartedAt { get; set; }

    /// <summary>First move into Done or Verified; a reopened ticket keeps it.</summary>
    public DateTimeOffset? DoneAt { get; set; }

    /// <summary>The day of <see cref="DoneAt"/> in the project's time zone (week buckets).</summary>
    public DateOnly? DoneDay { get; set; }

    /// <summary>Hours per status name, finished stays only.</summary>
    public Dictionary<string, double> StatusHours { get; set; } = [];
}

/// <summary>How many tickets of a project were to do, in progress and done at the end of a day (cumulative flow).</summary>
public sealed class FlowDay : IOrgScoped
{
    /// <summary>The project.</summary>
    public Guid ProjectId { get; init; }

    /// <summary>The day, in the project's time zone.</summary>
    public DateOnly Day { get; init; }

    /// <inheritdoc />
    public Guid OrgId { get; set; }

    /// <summary>Tickets to do.</summary>
    public int ToDo { get; set; }

    /// <summary>Tickets in progress.</summary>
    public int InProgress { get; set; }

    /// <summary>Tickets done.</summary>
    public int Done { get; set; }
}

/// <summary>One widget of a saved dashboard layout.</summary>
/// <param name="Id">Widget name, known to the web app.</param>
/// <param name="Width">Columns it spans, 1 to 3.</param>
public sealed record WidgetPlace(string Id, int Width);

/// <summary>A person's own order and size of the dashboard widgets, per scope (FR-8.5). No row = the default layout.</summary>
public sealed class DashboardLayout : IOrgScoped
{
    /// <inheritdoc />
    public Guid OrgId { get; set; }

    /// <summary>Whose layout.</summary>
    public Guid UserId { get; init; }

    /// <summary>Dashboard scope name.</summary>
    public required string Scope { get; init; }

    /// <summary>The widgets, in order.</summary>
    public List<WidgetPlace> Widgets { get; set; } = [];
}

/// <summary>One status move of a ticket.</summary>
/// <param name="From">Status name before.</param>
/// <param name="To">Status name after.</param>
/// <param name="At">When.</param>
public sealed record StatusMove(string? From, string? To, DateTimeOffset At);

/// <summary>One stay in a status.</summary>
/// <param name="Status">Status name.</param>
/// <param name="From">Entered.</param>
/// <param name="To">Left; null = still there.</param>
public sealed record Stay(string Status, DateTimeOffset From, DateTimeOffset? To);

/// <summary>Lead time, cycle time and percentiles, in one place so every chart agrees (FR-7.1, FR-8.3). Calendar time.</summary>
public static class FlowTimes
{
    /// <summary>The ticket's stays, oldest first. The status at creation is what the first move left.</summary>
    /// <param name="created">When the ticket was created.</param>
    /// <param name="current">Its status now (used when it never moved).</param>
    /// <param name="moves">Its status moves, in any order.</param>
    public static List<Stay> Stays(DateTimeOffset created, string current, IEnumerable<StatusMove> moves)
    {
        var stays = new List<Stay>();
        var (status, since) = ((string?)null, created);
        foreach (var m in moves.OrderBy(m => m.At))
        {
            stays.Add(new Stay(status ?? m.From ?? current, since, m.At));
            (status, since) = (m.To, m.At);
        }

        stays.Add(new Stay(status ?? current, since, null));
        return stays;
    }

    /// <summary>
    /// First start and first finish. A ticket created in a done status (an import of finished work) never counts as finished,
    /// and a start after the first finish (reopened work that skipped In progress before) is not a start.
    /// </summary>
    /// <param name="stays">From <see cref="Stays"/>.</param>
    /// <param name="category">Category of a status name; null when the status no longer exists.</param>
    public static (DateTimeOffset? Started, DateTimeOffset? Done) FirstTimes(IReadOnlyList<Stay> stays, Func<string, StatusCategory?> category)
    {
        var done = stays.Skip(1).FirstOrDefault(s => category(s.Status) == StatusCategory.Done)?.From;
        var started = stays.FirstOrDefault(s => category(s.Status) == StatusCategory.InProgress && !(s.From >= done))?.From;
        return category(stays[0].Status) == StatusCategory.Done ? (null, null) : (started, done);
    }

    /// <summary>Days between two moments, one decimal; null when one is missing or they are the wrong way round.</summary>
    /// <param name="from">Start.</param>
    /// <param name="to">End.</param>
    public static decimal? Days(DateTimeOffset? from, DateTimeOffset? to) =>
        to >= from ? Math.Round((decimal)(to.Value - from!.Value).TotalDays, 1, MidpointRounding.AwayFromZero) : null;

    /// <summary>Nearest-rank percentile: the value at rank ceil(p% of n). Null for no values.</summary>
    /// <param name="values">The values, in any order.</param>
    /// <param name="percent">1 to 100 (50 = median).</param>
    public static decimal? Percentile(IReadOnlyCollection<decimal> values, int percent) =>
        values.Count == 0 ? null : values.Order().ElementAt(((percent * values.Count) + 99) / 100 - 1);
}
