using System.Globalization;
using System.Linq.Expressions;
using System.Text;
using Microsoft.EntityFrameworkCore;
using Orgs.Application;
using Platform;
using Projects.Application;
using Projects.Domain;
using Tickets.Domain;
using Tickets.Endpoints;
using Tickets.Infrastructure;

namespace Tickets.Application;

/// <summary>What the deep dive measures. The first five are days per finished ticket, Done counts finished tickets, the rest count open tickets as they are now.</summary>
public enum InsightMetric
{
    /// <summary>First In progress → first Done or Verified.</summary>
    Cycle,

    /// <summary>Created → first Done or Verified.</summary>
    Lead,

    /// <summary>First commit → pull request opened.</summary>
    Coding,

    /// <summary>Pull request opened → merged.</summary>
    Review,

    /// <summary>Merged → Verified.</summary>
    Qa,

    /// <summary>First finished in the range and still done.</summary>
    Done,

    /// <summary>Open now.</summary>
    Open,

    /// <summary>Open and blocked now.</summary>
    Blocked,

    /// <summary>Open and past the due date.</summary>
    Overdue,

    /// <summary>Open and due in the next seven days.</summary>
    DueSoon,
}

/// <summary>What the deep dive groups by.</summary>
public enum InsightGroup
{
    /// <summary>Project.</summary>
    Project,

    /// <summary>Team of the assignee; someone in two teams counts in both.</summary>
    Team,

    /// <summary>Assignee.</summary>
    Person,

    /// <summary>Ticket type.</summary>
    Type,

    /// <summary>Label; a ticket with two labels counts in both.</summary>
    Label,
}

/// <summary>The question every insights endpoint answers for.</summary>
/// <param name="Scope">Whose work.</param>
/// <param name="ProjectId">The project, for the Project scope.</param>
/// <param name="TeamId">Only this team's work.</param>
/// <param name="From">First day.</param>
/// <param name="To">Last day.</param>
/// <param name="Today">Today for the user.</param>
public sealed record InsightRange(DashboardScope Scope, Guid? ProjectId, Guid? TeamId, DateOnly From, DateOnly To, DateOnly Today);

/// <summary>One week of the cycle-time trend.</summary>
/// <param name="Week">Its Monday.</param>
/// <param name="Count">Tickets finished.</param>
/// <param name="Median">Median days.</param>
/// <param name="P85">85th percentile.</param>
public sealed record TrendWeek(DateOnly Week, int Count, decimal? Median, decimal? P85);

/// <summary>One finished ticket in the scatter.</summary>
/// <param name="Key">Ticket key.</param>
/// <param name="Title">Title.</param>
/// <param name="Day">Finished on.</param>
/// <param name="Days">Cycle time.</param>
public sealed record TrendDot(string Key, string Title, DateOnly Day, decimal Days);

/// <summary>One bar of the lead-time distribution.</summary>
/// <param name="From">More than this many days (0 = from the start).</param>
/// <param name="To">Up to this many days; null = no limit.</param>
/// <param name="Count">Tickets.</param>
public sealed record LeadBucket(decimal From, decimal? To, int Count);

/// <summary>Cycle-time trend and lead-time distribution (FR-8.3).</summary>
/// <param name="From">First day covered.</param>
/// <param name="Weeks">Per week, oldest first.</param>
/// <param name="Dots">The finished tickets, newest first.</param>
/// <param name="Lead">Distribution.</param>
/// <param name="LeadMedian">Median lead time.</param>
/// <param name="LeadP85">85th percentile.</param>
public sealed record CycleTrend(DateOnly From, IReadOnlyList<TrendWeek> Weeks, IReadOnlyList<TrendDot> Dots, IReadOnlyList<LeadBucket> Lead, decimal? LeadMedian, decimal? LeadP85);

/// <summary>How a milestone is doing.</summary>
public enum MilestoneRisk
{
    /// <summary>No target date.</summary>
    NoDate,

    /// <summary>Nothing points to a slip.</summary>
    OnTrack,

    /// <summary>Overdue or blocked work, or far behind the calendar.</summary>
    AtRisk,

    /// <summary>The target date has passed.</summary>
    Late,
}

/// <summary>One upcoming milestone (FR-8.3).</summary>
/// <param name="Id">The milestone.</param>
/// <param name="ProjectId">Its project.</param>
/// <param name="ProjectName">Project name.</param>
/// <param name="Name">Name.</param>
/// <param name="TargetDate">Target date.</param>
/// <param name="Total">Tickets.</param>
/// <param name="Done">Tickets done.</param>
/// <param name="Risk">How it is doing.</param>
/// <param name="Why">The reason, in words.</param>
public sealed record UpcomingMilestone(Guid Id, Guid ProjectId, string ProjectName, string Name, DateOnly? TargetDate, int Total, int Done, MilestoneRisk Risk, string Why);

/// <summary>One row of the deep dive table.</summary>
/// <param name="Value">What to send back to open its tickets.</param>
/// <param name="Label">Group name.</param>
/// <param name="Tickets">Tickets counted.</param>
/// <param name="Points">Their points.</param>
/// <param name="Median">Median days; null for a metric that only counts.</param>
/// <param name="P85">85th percentile.</param>
public sealed record InsightRow(string Value, string Label, int Tickets, decimal Points, decimal? Median, decimal? P85);

/// <summary>Deep dive table (FR-8.1).</summary>
/// <param name="Rows">Largest first.</param>
/// <param name="Total">All tickets once, also when the groups overlap.</param>
public sealed record InsightTable(IReadOnlyList<InsightRow> Rows, InsightRow Total);

/// <summary>One ticket behind a number (FR-8.4).</summary>
/// <param name="Id">The ticket.</param>
/// <param name="Key">Ticket key.</param>
/// <param name="Title">Title.</param>
/// <param name="Type">Type.</param>
/// <param name="ProjectName">Project.</param>
/// <param name="Assignee">Assignee name.</param>
/// <param name="Status">Status name.</param>
/// <param name="Points">Points.</param>
/// <param name="DueDate">Due date.</param>
/// <param name="DoneDay">Finished on.</param>
/// <param name="Days">Days of the metric; for Blocked, how long it has been blocked.</param>
/// <param name="Reason">Why it is blocked.</param>
public sealed record InsightTicket(Guid Id, string Key, string Title, TicketType Type, string ProjectName, string Assignee, string Status, decimal? Points, DateOnly? DueDate, DateOnly? DoneDay, decimal? Days, string? Reason);

/// <summary>A page of the tickets behind a number.</summary>
/// <param name="Total">How many there are.</param>
/// <param name="Items">This page.</param>
public sealed record InsightTickets(int Total, IReadOnlyList<InsightTicket> Items);

/// <summary>Average days per ticket in one status.</summary>
/// <param name="Status">Status name.</param>
/// <param name="Days">Average days.</param>
public sealed record StatusTime(string Status, decimal Days);

/// <summary>Tickets per category at the end of a day.</summary>
/// <param name="Day">The day.</param>
/// <param name="ToDo">To do.</param>
/// <param name="InProgress">In progress.</param>
/// <param name="Done">Done.</param>
public sealed record FlowPoint(DateOnly Day, int ToDo, int InProgress, int Done);

/// <summary>Time in status and cumulative flow (canvas Deep dive).</summary>
/// <param name="Tickets">Finished tickets the averages cover.</param>
/// <param name="Statuses">Average time per status, workflow order.</param>
/// <param name="Days">Cumulative flow.</param>
public sealed record FlowView(int Tickets, IReadOnlyList<StatusTime> Statuses, IReadOnlyList<FlowPoint> Days);

/// <summary>Insights (FR-7.1, 7.5, 8.1, 8.3, 15.5). Everything starts from the dashboard's permission scope.</summary>
/// <param name="db">The module database.</param>
/// <param name="dashboard">Scope filter shared with the dashboard, so a number and its list agree.</param>
/// <param name="work">Projects the user can see.</param>
/// <param name="orgs">Orgs module API.</param>
/// <param name="time">Clock.</param>
public sealed class InsightQueries(TicketsDbContext db, DashboardQueries dashboard, WorkQueries work, IOrgsApi orgs, TimeProvider time)
{
    /// <summary>Weeks in the trend.</summary>
    private const int Weeks = 12;

    /// <summary>Tickets drawn in the scatter; the numbers use all of them.</summary>
    private const int MaxDots = 400;

    /// <summary>Rows per page (drill-down and feeds).</summary>
    public const int PageSize = 50;

    /// <summary>Upper ends of the lead-time bars, in days.</summary>
    private static readonly decimal[] LeadEnds = [1, 2, 3, 5, 8, 13, 21];

    private sealed record Row(
        Guid Id, Guid ProjectId, int Number, string Title, TicketType Type, Guid? AssigneeUserId, List<string> Labels, decimal? Points, Guid StatusId, DateOnly? DueDate,
        string? BlockedReason, DateTimeOffset? BlockedAt, DateTimeOffset CreatedAt, DateTimeOffset? FirstCommitAt, DateTimeOffset? PrOpenedAt, DateTimeOffset? PrMergedAt,
        DateTimeOffset? VerifiedAt, DateTimeOffset? StartedAt, DateTimeOffset? DoneAt, DateOnly? DoneDay, Dictionary<string, double>? StatusHours);

    /// <summary>Cycle-time trend with its scatter, and the lead-time distribution, over the last twelve weeks. Null = no such project or team.</summary>
    /// <param name="range">Whose work; the dates are worked out here.</param>
    /// <param name="ct">Cancels the request.</param>
    public async Task<CycleTrend?> CycleAsync(InsightRange range, CancellationToken ct)
    {
        var from = MyDayPlanner.WeekStart(range.Today).AddDays(-7 * (Weeks - 1));
        if (await dashboard.FilterAsync(range.Scope, range.ProjectId, range.TeamId, ct) is not { } f)
        {
            return null;
        }

        var rows = await FinishedAsync(f, from, range.Today, range.Today, ct);
        var cycle = rows.Select(r => (Row: r, Days: DaysOf(r, InsightMetric.Cycle))).Where(x => x.Days is not null).ToList();
        var lead = rows.Select(r => DaysOf(r, InsightMetric.Lead)!.Value).ToList();
        var byWeek = cycle.ToLookup(x => MyDayPlanner.WeekStart(x.Row.DoneDay!.Value), x => x.Days!.Value);
        return new CycleTrend(
            from,
            [.. Enumerable.Range(0, Weeks).Select(i => from.AddDays(7 * i)).Select(w => (Week: w, Days: byWeek[w].ToList()))
                .Select(w => new TrendWeek(w.Week, w.Days.Count, FlowTimes.Percentile(w.Days, 50), FlowTimes.Percentile(w.Days, 85)))],
            [.. cycle.OrderByDescending(x => x.Row.DoneAt).Take(MaxDots).Select(x => new TrendDot(Key(f, x.Row), x.Row.Title, x.Row.DoneDay!.Value, x.Days!.Value))],
            [.. LeadEnds.Append(decimal.MaxValue).Select((end, i) => (From: i == 0 ? 0 : LeadEnds[i - 1], To: end))
                .Select(b => new LeadBucket(b.From, b.To == decimal.MaxValue ? null : b.To, lead.Count(d => (d > b.From || b.From == 0) && d <= b.To)))],
            FlowTimes.Percentile(lead, 50), FlowTimes.Percentile(lead, 85));
    }

    /// <summary>The next four open milestones: late ones first, then by target date. Null = no such project.</summary>
    /// <param name="scope">Whose work.</param>
    /// <param name="projectId">The project, for the Project scope.</param>
    /// <param name="today">Today for the user.</param>
    /// <param name="ct">Cancels the request.</param>
    public async Task<IReadOnlyList<UpcomingMilestone>?> MilestonesAsync(DashboardScope scope, Guid? projectId, DateOnly today, CancellationToken ct)
    {
        if (await dashboard.FilterAsync(scope == DashboardScope.Project ? scope : DashboardScope.Portfolio, projectId, null, ct) is not { } f)
        {
            return null;
        }

        var ids = f.Scope.ProjectIds;
        var next = await db.Milestones.AsNoTracking().Where(m => ids.Contains(m.ProjectId) && (m.Status == MilestoneStatus.Planned || m.Status == MilestoneStatus.Active))
            .OrderBy(m => m.TargetDate == null).ThenBy(m => m.TargetDate).ThenBy(m => m.CreatedAt).Take(4).ToListAsync(ct);
        var nextIds = next.Select(m => (Guid?)m.Id).ToList();
        var tickets = (await db.Tickets.AsNoTracking().Where(t => nextIds.Contains(t.MilestoneId)).ToListAsync(ct)).ToLookup(t => t.MilestoneId);
        var done = f.Scope.DoneIds.ToHashSet();
        return [.. next.Select(m =>
        {
            var mine = tickets[m.Id].ToList();
            var p = MilestoneEndpoints.ProgressOf(mine, done, today);
            var (risk, why) = Risk(m, p, mine.Count(t => t.BlockedAt is not null && !done.Contains(t.StatusId)), today);
            return new UpcomingMilestone(m.Id, m.ProjectId, f.Scope.ProjectName(m.ProjectId), m.Name, m.TargetDate, p.Total, p.Done, risk, why);
        })];
    }

    /// <summary>Risk of a milestone, with the reason. Behind = the share of time used is more than 20 points ahead of the share of tickets done.</summary>
    /// <param name="m">The milestone.</param>
    /// <param name="p">Its progress.</param>
    /// <param name="blocked">Blocked open tickets in it.</param>
    /// <param name="today">Today for the user.</param>
    internal static (MilestoneRisk Risk, string Why) Risk(Milestone m, MilestoneEndpoints.Progress p, int blocked, DateOnly today)
    {
        if (m.TargetDate is not { } target)
        {
            return (MilestoneRisk.NoDate, "No target date");
        }

        var open = p.Total - p.Done;
        if (target < today)
        {
            var late = today.DayNumber - target.DayNumber;
            return (MilestoneRisk.Late, $"{late} {(late == 1 ? "day" : "days")} past the target date, {open} open");
        }

        if (p.Overdue > 0 || blocked > 0)
        {
            return (MilestoneRisk.AtRisk, string.Join(", ", new[] { blocked > 0 ? $"{blocked} blocked" : null, p.Overdue > 0 ? $"{p.Overdue} overdue" : null }.OfType<string>()));
        }

        var start = DateOnly.FromDateTime(m.CreatedAt.UtcDateTime).DayNumber;
        var used = target.DayNumber > start ? 100 * (today.DayNumber - start) / (target.DayNumber - start) : 100;
        var finished = p.Total == 0 ? 0 : 100 * p.Done / p.Total;
        return open > 0 && used > finished + 20
            ? (MilestoneRisk.AtRisk, $"{used}% of the time used, {finished}% done")
            : (MilestoneRisk.OnTrack, p.Total == 0 ? "No tickets yet" : $"{open} open");
    }

    /// <summary>Deep dive table. Null = no such project or team.</summary>
    /// <param name="metric">What to measure.</param>
    /// <param name="by">What to group by.</param>
    /// <param name="range">Whose work and when.</param>
    /// <param name="ct">Cancels the request.</param>
    public async Task<InsightTable?> TableAsync(InsightMetric metric, InsightGroup by, InsightRange range, CancellationToken ct)
    {
        if (await LoadAsync(metric, range, ct) is not { } loaded)
        {
            return null;
        }

        var (f, rows) = loaded;

        var groups = await GroupsAsync(by, f, ct);
        InsightRow Sum(string value, string label, IReadOnlyCollection<Row> of)
        {
            var days = of.Select(r => DaysOf(r, metric)).OfType<decimal>().ToList();
            var timed = metric <= InsightMetric.Qa;
            return new InsightRow(value, label, of.Count, of.Sum(r => r.Points ?? 0), timed ? FlowTimes.Percentile(days, 50) : null, timed ? FlowTimes.Percentile(days, 85) : null);
        }

        return new InsightTable(
            [.. rows.SelectMany(r => groups.Values(r).Select(v => (v, r))).GroupBy(x => x.v, x => x.r)
                .Select(g => Sum(g.Key, groups.Label(g.Key), g.ToList())).OrderByDescending(r => r.Tickets).ThenBy(r => r.Label, StringComparer.CurrentCultureIgnoreCase)],
            Sum("", "All", rows));
    }

    /// <summary>The table as CSV; every cell is formula-safe.</summary>
    /// <param name="table">The table.</param>
    /// <param name="metric">What it measures.</param>
    /// <param name="by">What it groups by.</param>
    public static string TableCsv(InsightTable table, InsightMetric metric, InsightGroup by)
    {
        static string N(decimal? d) => d?.ToString(CultureInfo.InvariantCulture) ?? "";
        var timed = metric <= InsightMetric.Qa;
        var csv = new StringBuilder(Csv.Line([by.ToString(), "Tickets", "Points", .. timed ? new[] { "Median days", "P85 days" } : []]));
        foreach (var r in table.Rows.Append(table.Total))
        {
            csv.Append(Csv.Line([r.Label, r.Tickets.ToString(CultureInfo.InvariantCulture), N(r.Points), .. timed ? new[] { N(r.Median), N(r.P85) } : []]));
        }

        return csv.ToString();
    }

    /// <summary>The tickets behind one number (FR-8.4). Null = no such project or team.</summary>
    /// <param name="metric">What was measured.</param>
    /// <param name="by">What it was grouped by; null = every group.</param>
    /// <param name="value">The group; null = every group.</param>
    /// <param name="over">Only tickets with more than this many days.</param>
    /// <param name="upTo">Only tickets with at most this many days.</param>
    /// <param name="page">Page, from 0.</param>
    /// <param name="range">Whose work and when.</param>
    /// <param name="ct">Cancels the request.</param>
    public async Task<InsightTickets?> TicketsAsync(InsightMetric metric, InsightGroup? by, string? value, decimal? over, decimal? upTo, int page, InsightRange range, CancellationToken ct)
    {
        if (await LoadAsync(metric, range, ct) is not { } loaded)
        {
            return null;
        }

        var (f, rows) = loaded;

        if (by is { } b && value is not null)
        {
            var groups = await GroupsAsync(b, f, ct);
            rows = [.. rows.Where(r => groups.Values(r).Contains(value))];
        }

        var people = await NamesAsync(ct);
        var all = rows.Select(r => (Row: r, Days: metric == InsightMetric.Blocked ? FlowTimes.Days(r.BlockedAt, time.GetUtcNow()) : DaysOf(r, metric)))
            .Where(x => (over is null || x.Days > over) && (upTo is null || x.Days <= upTo))
            .OrderByDescending(x => x.Days).ThenBy(x => x.Row.DueDate ?? DateOnly.MaxValue).ThenByDescending(x => x.Row.DoneAt).ThenBy(x => x.Row.Number).ToList();
        return new InsightTickets(all.Count, [.. all.Skip(page * PageSize).Take(PageSize).Select(x => new InsightTicket(
            x.Row.Id, Key(f, x.Row), x.Row.Title, x.Row.Type, f.Scope.ProjectName(x.Row.ProjectId),
            x.Row.AssigneeUserId is { } u ? people.GetValueOrDefault(u, "Former member") : "Unassigned",
            f.Scope.StatusName(x.Row.StatusId), x.Row.Points, x.Row.DueDate, x.Row.DoneDay, x.Days, x.Row.BlockedReason))]);
    }

    /// <summary>Average time in each status for tickets finished in the range, and the cumulative flow. Null = no such project or team.</summary>
    /// <param name="range">Whose work and when.</param>
    /// <param name="ct">Cancels the request.</param>
    public async Task<FlowView?> FlowAsync(InsightRange range, CancellationToken ct)
    {
        if (await dashboard.FilterAsync(range.Scope, range.ProjectId, range.TeamId, ct) is not { } f)
        {
            return null;
        }

        var rows = await FinishedAsync(f, range.From, range.To, range.Today, ct);
        // Workflow order; a status that no longer exists in any project is left out.
        var statuses = f.Scope.Projects.SelectMany(p => p.Statuses).Where(s => s.Category != StatusCategory.Done)
            .GroupBy(s => s.Name, StringComparer.OrdinalIgnoreCase).OrderBy(g => g.Min(s => s.Position)).Select(g => g.First().Name).ToList();
        var averages = statuses.Select(name => new StatusTime(name, rows.Count == 0 ? 0 : Math.Round(
            (decimal)rows.Sum(r => r.StatusHours!.Where(h => h.Key.Equals(name, StringComparison.OrdinalIgnoreCase)).Sum(h => h.Value)) / 24 / rows.Count, 1, MidpointRounding.AwayFromZero))).ToList();

        // Per project, so a team or person filter does not change it.
        var ids = f.Scope.ProjectIds;
        var days = await db.FlowDays.Where(d => ids.Contains(d.ProjectId) && d.Day >= range.From && d.Day <= range.To).GroupBy(d => d.Day)
            .Select(g => new { g.Key, ToDo = g.Sum(d => d.ToDo), InProgress = g.Sum(d => d.InProgress), Done = g.Sum(d => d.Done) }).OrderBy(d => d.Key).ToListAsync(ct);
        return new FlowView(rows.Count, averages, [.. days.Select(d => new FlowPoint(d.Key, d.ToDo, d.InProgress, d.Done))]);
    }

    /// <summary>One page of ticket events, newest first, from projects the user can see (FR-7.5).</summary>
    /// <param name="projectId">Only this project.</param>
    /// <param name="userId">Only what this person did.</param>
    /// <param name="before">Id of the last event already shown.</param>
    /// <param name="ct">Cancels the request.</param>
    public async Task<object> FeedAsync(Guid? projectId, Guid? userId, Guid? before, CancellationToken ct)
    {
        var scope = await work.ScopeAsync(ct, projectId);
        var ids = scope.ProjectIds;
        var events = from a in db.Activity
                     join t in db.Tickets on a.TicketId equals t.Id
                     where ids.Contains(t.ProjectId) && (userId == null || a.ActorUserId == userId)
                     select new { a.Id, a.TicketId, a.At, a.ActorName, a.Kind, a.Changes, t.ProjectId, t.Number, t.Title };
        if (before is { } id)
        {
            // Looked up inside the same scope; an id from elsewhere finds nothing and the page is empty.
            var at = await events.Where(e => e.Id == id).Select(e => (DateTimeOffset?)e.At).FirstOrDefaultAsync(ct);
            events = events.Where(e => e.At < at || (e.At == at && e.Id.CompareTo(id) < 0));
        }

        var page = await events.OrderByDescending(e => e.At).ThenByDescending(e => e.Id).Take(PageSize + 1).ToListAsync(ct);
        var keys = scope.Projects.ToDictionary(p => p.Id, p => p.Key);
        return new
        {
            Items = page.Take(PageSize).Select(e => new { e.Id, e.TicketId, Key = $"{keys[e.ProjectId]}-{e.Number}", e.Title, ProjectName = scope.ProjectName(e.ProjectId), e.ActorName, e.Kind, e.Changes, e.At }),
            Next = page.Count > PageSize ? page[PageSize - 1].Id : (Guid?)null,
        };
    }

    private async Task<(DashboardQueries.Filtered Filter, List<Row> Rows)?> LoadAsync(InsightMetric metric, InsightRange range, CancellationToken ct)
    {
        if (await dashboard.FilterAsync(range.Scope, range.ProjectId, range.TeamId, ct) is not { } f)
        {
            return null;
        }

        if (metric is InsightMetric.Done)
        {
            var done = f.Scope.DoneIds.ToHashSet();
            return (f, [.. (await FinishedAsync(f, range.From, range.To, range.Today, ct)).Where(r => done.Contains(r.StatusId))]);
        }

        if (metric < InsightMetric.Done)
        {
            return (f, [.. (await FinishedAsync(f, range.From, range.To, range.Today, ct)).Where(r => DaysOf(r, metric) is not null)]);
        }

        var (today, weekEnd) = (range.Today, range.Today.AddDays(7));
        var open = f.Scope.Open(f.Tickets);
        open = metric switch
        {
            InsightMetric.Blocked => open.Where(t => t.BlockedAt != null),
            InsightMetric.Overdue => open.Where(t => t.DueDate < today),
            InsightMetric.DueSoon => open.Where(t => t.DueDate >= today && t.DueDate < weekEnd),
            _ => open,
        };
        return (f, await open.Select(Slim).ToListAsync(ct));
    }

    // shortcut: one slim row per ticket finished in the range, grouped in memory; aggregate in SQL when a range passes ~20k tickets.
    private async Task<List<Row>> FinishedAsync(DashboardQueries.Filtered f, DateOnly from, DateOnly to, DateOnly today, CancellationToken ct)
    {
        // "Up to today" has no end: a project further east may already count tomorrow.
        var end = to >= today ? DateOnly.MaxValue : to;
        return await (from t in f.Tickets
                      join x in db.TicketFlow on t.Id equals x.TicketId
                      where x.DoneDay >= @from && x.DoneDay <= end
                      select new Row(t.Id, t.ProjectId, t.Number, t.Title, t.Type, t.AssigneeUserId, t.Labels, t.Points, t.StatusId, t.DueDate, t.BlockedReason, t.BlockedAt, t.CreatedAt,
                          t.FirstCommitAt, t.PrOpenedAt, t.PrMergedAt, t.VerifiedAt, x.StartedAt, x.DoneAt, x.DoneDay, x.StatusHours)).AsNoTracking().ToListAsync(ct);
    }

    private static readonly Expression<Func<Ticket, Row>> Slim = t => new Row(
        t.Id, t.ProjectId, t.Number, t.Title, t.Type, t.AssigneeUserId, t.Labels, t.Points, t.StatusId, t.DueDate, t.BlockedReason, t.BlockedAt, t.CreatedAt,
        t.FirstCommitAt, t.PrOpenedAt, t.PrMergedAt, t.VerifiedAt, null, null, null, null);

    private static decimal? DaysOf(Row r, InsightMetric metric) => metric switch
    {
        InsightMetric.Cycle => FlowTimes.Days(r.StartedAt, r.DoneAt),
        InsightMetric.Lead => FlowTimes.Days(r.CreatedAt, r.DoneAt),
        InsightMetric.Coding => FlowTimes.Days(r.FirstCommitAt, r.PrOpenedAt),
        InsightMetric.Review => FlowTimes.Days(r.PrOpenedAt, r.PrMergedAt),
        InsightMetric.Qa => FlowTimes.Days(r.PrMergedAt, r.VerifiedAt),
        _ => null,
    };

    private static string Key(DashboardQueries.Filtered f, Row r) => $"{f.Scope.Projects.First(p => p.Id == r.ProjectId).Key}-{r.Number}";

    private async Task<Dictionary<Guid, string>> NamesAsync(CancellationToken ct) =>
        (await orgs.GetMembersAsync(ct, deactivated: true)).ToDictionary(m => m.UserId, m => m.Active ? m.Name : $"{m.Name} (deactivated)");

    private sealed record Groups(Func<Row, IEnumerable<string>> Values, Func<string, string> Label);

    private async Task<Groups> GroupsAsync(InsightGroup by, DashboardQueries.Filtered f, CancellationToken ct)
    {
        const string none = "none";
        switch (by)
        {
            case InsightGroup.Project:
                return new Groups(r => [r.ProjectId.ToString()], v => f.Scope.ProjectName(Guid.Parse(v)));
            case InsightGroup.Team:
                var teams = await orgs.GetTeamsAsync(ct);
                var names = teams.ToDictionary(t => t.Id.ToString(), t => t.Name);
                return new Groups(r => teams.Where(t => r.AssigneeUserId is { } u && t.UserIds.Contains(u)).Select(t => t.Id.ToString()).DefaultIfEmpty(none), v => names.GetValueOrDefault(v, "No team"));
            case InsightGroup.Person:
                var people = await NamesAsync(ct);
                return new Groups(r => [r.AssigneeUserId?.ToString() ?? none], v => v == none ? "Unassigned" : people.GetValueOrDefault(Guid.Parse(v), "Former member"));
            case InsightGroup.Label:
                return new Groups(r => r.Labels.Distinct().DefaultIfEmpty(none), v => v == none ? "No label" : v);
            default:
                return new Groups(r => [r.Type.ToString()], v => v == nameof(TicketType.SubTask) ? "Sub-task" : v);
        }
    }
}
