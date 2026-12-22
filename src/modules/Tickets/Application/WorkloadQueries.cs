using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using Orgs.Application;
using Platform;
using Projects.Application;
using Projects.Domain;
using Tickets.Domain;
using Tickets.Infrastructure;

namespace Tickets.Application;

/// <summary>Planned vs available hours.</summary>
/// <param name="Planned">Remaining estimates of the work in the period.</param>
/// <param name="Available">Hours the person has.</param>
/// <param name="Percent">Planned share; null when there is work but no time.</param>
/// <param name="LeaveDays">Working days lost to leave.</param>
/// <param name="NoEstimate">Open tickets in the period without hours (they count as 0).</param>
public sealed record Load(decimal Planned, decimal Available, decimal? Percent, decimal LeaveDays, int NoEstimate)
{
    /// <summary>More planned than available.</summary>
    public bool Over => Planned > Available;
}

/// <summary>A person's load by week.</summary>
/// <param name="UserId">The person.</param>
/// <param name="Name">Their name.</param>
/// <param name="Title">Job title.</param>
/// <param name="Cells">One per week.</param>
public sealed record PersonWeeks(Guid UserId, string Name, string? Title, IReadOnlyList<Load> Cells);

/// <summary>The heatmap.</summary>
/// <param name="Weeks">First day (Monday) of each week.</param>
/// <param name="People">Rows.</param>
public sealed record Workload(IReadOnlyList<DateOnly> Weeks, IReadOnlyList<PersonWeeks> People);

/// <summary>A ticket behind a cell.</summary>
/// <param name="Id">Ticket id.</param>
/// <param name="Key">KEY-n.</param>
/// <param name="Title">Title.</param>
/// <param name="Hours">Its hours in that week; null = no estimate.</param>
/// <param name="Why">Sprint name or due date.</param>
public sealed record CellTicket(Guid Id, string Key, string Title, decimal? Hours, string Why);

/// <summary>What the assignee picker shows for one person.</summary>
/// <param name="UserId">The person.</param>
/// <param name="Name">Their name.</param>
/// <param name="Free">Free hours in the period, before this ticket.</param>
/// <param name="After">Load with this ticket.</param>
/// <param name="OnLeave">On leave on the due date.</param>
/// <param name="Warning">Text of the warning, or null.</param>
/// <param name="Reason">Why they are suggested, or null.</param>
public sealed record AssigneeOption(Guid UserId, string Name, decimal Free, Load After, bool OnLeave, string? Warning, string? Reason);

/// <summary>The ticket being assigned.</summary>
/// <param name="TicketId">Its id; null while it is being created.</param>
/// <param name="Title">Title (similar work, skills).</param>
/// <param name="Labels">Labels.</param>
/// <param name="Hours">Estimate.</param>
/// <param name="SprintId">Its sprint.</param>
/// <param name="DueDate">Its due date.</param>
public sealed record AssignSubject(Guid? TicketId, string Title, IReadOnlyList<string> Labels, decimal? Hours, Guid? SprintId, DateOnly? DueDate);

/// <summary>
/// Workload (FR-6.2 to 6.4). Planned hours are remaining estimates (hours minus logged time) of the open tickets the caller can see: a sprint ticket
/// is spread over the sprint's working days still ahead, any other ticket counts in the week it is due (overdue = now). The past is not counted
/// on either side, so "this week" compares what is left to do with the time that is left.
/// </summary>
public sealed class WorkloadQueries(TicketsDbContext db, WorkQueries work, IProjectsApi projects, IOrgsApi orgs, ICurrentUser me, TimeProvider time, IOptions<SuggestionWeights> weights)
{
    /// <summary>An open ticket with its remaining hours.</summary>
    internal sealed record Item(Guid Id, Guid ProjectId, int Number, string Title, Guid UserId, Guid? SprintId, DateOnly? DueDate, decimal? Remaining);

    /// <summary>Working days and holidays that apply to the numbers, with the focus factor.</summary>
    internal sealed record Calendar(IReadOnlyList<DayOfWeek> WorkingDays, IReadOnlyList<DateOnly> Holidays, decimal Focus, DateOnly Today);

    /// <summary>Monday of the day's week.</summary>
    /// <param name="day">Any day.</param>
    public static DateOnly WeekOf(DateOnly day) => day.AddDays(-(((int)day.DayOfWeek + 6) % 7));

    /// <summary>The heatmap; null when the project or team can't be seen.</summary>
    /// <param name="from">A day in the first week; null = this week.</param>
    /// <param name="weeks">Number of weeks.</param>
    /// <param name="projectId">Only this project's people, by its calendar and focus factor. Their hours still count all their work.</param>
    /// <param name="teamId">Only this team.</param>
    /// <param name="ct">Cancels the request.</param>
    public async Task<Workload?> WeeksAsync(DateOnly? from, int weeks, Guid? projectId, Guid? teamId, CancellationToken ct)
    {
        var scope = await work.ScopeAsync(ct);
        if (projectId is { } pid && scope.Projects.All(p => p.Id != pid))
        {
            return null;
        }

        var people = await VisiblePeopleAsync(scope, projectId, ct);
        if (teamId is { } tid)
        {
            if (await orgs.GetTeamAsync(tid, ct) is not { } team)
            {
                return null;
            }

            people = [.. people.Where(p => team.Contains(p.UserId))];
        }

        var calendar = await CalendarAsync(projectId, ct);
        var first = WeekOf(from ?? calendar.Today);
        var starts = Enumerable.Range(0, weeks).Select(i => first.AddDays(7 * i)).ToList();
        var ids = people.Select(p => p.UserId).ToList();
        var items = (await ItemsAsync(scope, ids, ct)).ToLookup(i => i.UserId);
        var spread = await SpreadAsync(items.SelectMany(g => g), ct);
        var leave = (await orgs.GetLeaveAsync(first, starts[^1].AddDays(6), ct)).ToLookup(l => l.UserId);
        return new Workload(starts, [.. people.Select(p => new PersonWeeks(p.UserId, p.Name, p.Title,
            [.. starts.Select(w => LoadOf(items[p.UserId], spread, p.WeeklyHours, calendar, [.. leave[p.UserId]], w, w.AddDays(6)))]))]);
    }

    /// <summary>The tickets behind one cell; null when the caller may not see this person's load.</summary>
    /// <param name="userId">The person.</param>
    /// <param name="week">A day in the week.</param>
    /// <param name="ct">Cancels the request.</param>
    public async Task<IReadOnlyList<CellTicket>?> CellAsync(Guid userId, DateOnly week, CancellationToken ct)
    {
        var scope = await work.ScopeAsync(ct);
        if ((await VisiblePeopleAsync(scope, null, ct)).All(p => p.UserId != userId))
        {
            return null;
        }

        var start = WeekOf(week);
        var items = await ItemsAsync(scope, [userId], ct);
        var spread = await SpreadAsync(items, ct);
        var keys = scope.Projects.ToDictionary(p => p.Id, p => p.Key);
        return [.. items.Select(i => (i, Share: spread.Share(i, start, start.AddDays(6)))).Where(x => x.Share > 0)
            .Select(x => new CellTicket(x.i.Id, $"{keys[x.i.ProjectId]}-{x.i.Number}", x.i.Title, x.i.Remaining is { } r ? Math.Round(r * x.Share, 1) : null, spread.Why(x.i)))
            .OrderByDescending(t => t.Hours)];
    }

    /// <summary>
    /// Everyone who could take the ticket, with their load after taking it, up to three of them with a reason to pick them.
    /// Someone who may only assign themselves gets only their own row.
    /// </summary>
    /// <param name="access">The caller's access to the project.</param>
    /// <param name="s">The ticket.</param>
    /// <param name="ct">Cancels the request.</param>
    public async Task<IReadOnlyList<AssigneeOption>> AssigneesAsync(ProjectAccess access, AssignSubject s, CancellationToken ct)
    {
        var candidates = (await projects.GetPeopleAsync(access.ProjectId, ct))
            .Where(p => p.Active && p.Role != ProjectRole.Viewer && (access.Can(Permissions.TicketAssignAny) || p.UserId == me.UserId)).ToList();
        var checks = await CheckAsync(access.ProjectId, s, [.. candidates.Select(c => c.UserId)], ct);
        var skills = (await orgs.GetMembersAsync(ct)).ToDictionary(m => m.UserId, m => m.Skills);
        var words = Words(s.Title);
        var similar = await SimilarAsync(access.ProjectId, s, words, ct);
        var w = weights.Value;
        var most = checks.Values.Select(c => c.Free).DefaultIfEmpty(0).Max();
        var scored = candidates.Select(c =>
        {
            var check = checks[c.UserId];
            var skill = skills.GetValueOrDefault(c.UserId, []).FirstOrDefault(k => s.Labels.Contains(k, StringComparer.OrdinalIgnoreCase) || words.Contains(k.ToLowerInvariant()));
            var closed = similar.GetValueOrDefault(c.UserId);
            var fits = !check.OnLeave && !check.After.Over && check.Free > 0;
            var score = !fits ? 0 : (w.Free * (double)(check.Free / most)) + (skill is null ? 0 : w.Skill) + (w.Similar * Math.Min(1, closed / 5.0));
            var reason = string.Join(" · ", new[] { $"{check.Free:0.#} h free", skill is null ? null : $"skill: {skill}", closed == 0 ? null : $"closed {closed} similar" }.OfType<string>());
            return (Option: new AssigneeOption(c.UserId, c.Name, check.Free, check.After, check.OnLeave, check.Warning, null), Score: score, Reason: reason);
        }).ToList();
        var best = scored.Where(x => x.Score > 0).OrderByDescending(x => x.Score).ThenBy(x => x.Option.Name).Take(w.Max).ToDictionary(x => x.Option.UserId, x => x.Reason);
        return [.. scored.OrderByDescending(x => best.ContainsKey(x.Option.UserId) ? x.Score : -1).ThenBy(x => x.Option.Name)
            .Select(x => x.Option with { Reason = best.GetValueOrDefault(x.Option.UserId) })];
    }

    /// <summary>The warning to log when this person takes the ticket ("117.2% of 51.2 h in Sprint 5"), or null when it fits.</summary>
    /// <param name="projectId">The project.</param>
    /// <param name="s">The ticket.</param>
    /// <param name="userId">The new assignee.</param>
    /// <param name="ct">Cancels the request.</param>
    public async Task<string?> WarningAsync(Guid projectId, AssignSubject s, Guid userId, CancellationToken ct) =>
        s.SprintId is null && s.DueDate is null ? null : (await CheckAsync(projectId, s, [userId], ct))[userId].Warning;

    /// <summary>Committed vs capacity of a sprint, per person of the project (backlog header).</summary>
    /// <param name="projectId">The project.</param>
    /// <param name="sprint">The sprint.</param>
    /// <param name="rules">The project's rules.</param>
    /// <param name="people">The project's people.</param>
    /// <param name="ct">Cancels the request.</param>
    public async Task<IReadOnlyList<PersonWeeks>> SprintAsync(Guid projectId, Sprint sprint, SprintRules rules, IReadOnlyList<PersonInfo> people, CancellationToken ct)
    {
        var scope = await work.ScopeAsync(ct, projectId);
        var active = people.Where(p => p.Active && p.Role != ProjectRole.Viewer).ToList();
        var items = (await ItemsAsync(scope, [.. active.Select(p => p.UserId)], ct)).Where(i => i.SprintId == sprint.Id).ToLookup(i => i.UserId);
        var spread = await SpreadAsync(items.SelectMany(g => g), ct);
        var hours = (await orgs.GetMembersAsync(ct)).ToDictionary(m => m.UserId, m => m.WeeklyHours);
        var leave = (await orgs.GetLeaveAsync(sprint.StartDate, sprint.EndDate, ct)).ToLookup(l => l.UserId);
        var calendar = new Calendar(rules.WorkingDays, rules.Holidays, rules.FocusFactor, rules.Today);
        return [.. active.Select(p => new PersonWeeks(p.UserId, p.Name, null,
            [LoadOf(items[p.UserId], spread, hours.GetValueOrDefault(p.UserId), calendar, [.. leave[p.UserId]], sprint.StartDate, sprint.EndDate)]))];
    }

    private sealed record Check(decimal Free, Load After, bool OnLeave, string? Warning);

    /// <summary>Load of each person in the ticket's period (its sprint, else the week it is due, else this week) with and without the ticket.</summary>
    private async Task<Dictionary<Guid, Check>> CheckAsync(Guid projectId, AssignSubject s, List<Guid> userIds, CancellationToken ct)
    {
        var calendar = await CalendarAsync(projectId, ct);
        var sprint = s.SprintId is { } sid ? await db.Sprints.AsNoTracking().FirstOrDefaultAsync(x => x.Id == sid && x.Status != SprintStatus.Completed, ct) : null;
        var week = WeekOf(s.DueDate is { } due && due > calendar.Today ? due : calendar.Today);
        var (from, to, period) = sprint is not null ? (sprint.StartDate, sprint.EndDate, sprint.Name) : (week, week.AddDays(6), $"the week of {week:d MMM}");
        var items = (await ItemsAsync(await work.ScopeAsync(ct), userIds, ct)).Where(i => i.Id != s.TicketId).ToLookup(i => i.UserId);
        var spread = await SpreadAsync(items.SelectMany(g => g), ct);
        var members = (await orgs.GetMembersAsync(ct)).ToDictionary(m => m.UserId);
        var leave = (await orgs.GetLeaveAsync(from < s.DueDate ? from : s.DueDate ?? from, to > s.DueDate ? to : s.DueDate ?? to, ct)).ToLookup(l => l.UserId);
        var logged = s.TicketId is { } tid ? await db.TimeEntries.Where(e => e.TicketId == tid).SumAsync(e => (int?)e.Minutes, ct) ?? 0 : 0;
        var mine = Math.Max(0, (s.Hours ?? 0) - (logged / 60m));
        return userIds.ToDictionary(id => id, id =>
        {
            var before = LoadOf(items[id], spread, members.GetValueOrDefault(id)?.WeeklyHours ?? 0, calendar, [.. leave[id]], from, to);
            var planned = before.Planned + mine;
            var after = before with { Planned = planned, Percent = Capacity.Percent(planned, before.Available) };
            var away = s.DueDate is { } d && leave[id].Any(l => l.Start <= d && l.End >= d);
            var dated = sprint is not null || s.DueDate is not null;
            var texts = new[]
            {
                dated && after.Over ? after.Percent is { } pct ? FormattableString.Invariant($"{pct:0.#}% of {after.Available:0.#} h in {period}") : $"no time left in {period}" : null,
                away ? "on leave on the due date" : null,
            }.OfType<string>().ToList();
            return new Check(Math.Max(0, before.Available - before.Planned), after, away, texts.Count == 0 ? null : string.Join(", ", texts));
        });
    }

    /// <summary>Tickets of this project closed lately per person that share a label or a title word.</summary>
    private async Task<Dictionary<Guid, int>> SimilarAsync(Guid projectId, AssignSubject s, HashSet<string> words, CancellationToken ct)
    {
        var done = (await projects.GetStatusesAsync(projectId, ct)).Where(x => x.Category == StatusCategory.Done).Select(x => x.Id).ToList();
        var since = time.GetUtcNow().AddDays(-weights.Value.SimilarDays);
        // shortcut: "closed" = done now and touched in the window, newest 500; use a closed-at stamp when Insights adds one.
        var closed = await db.Tickets.Where(t => t.ProjectId == projectId && t.AssigneeUserId != null && done.Contains(t.StatusId) && t.UpdatedAt >= since && t.Id != s.TicketId)
            .OrderByDescending(t => t.UpdatedAt).Take(500).Select(t => new { UserId = t.AssigneeUserId!.Value, t.Title, t.Labels }).ToListAsync(ct);
        return closed.Where(t => t.Labels.Intersect(s.Labels, StringComparer.OrdinalIgnoreCase).Any() || Words(t.Title).Overlaps(words))
            .GroupBy(t => t.UserId).ToDictionary(g => g.Key, g => g.Count());
    }

    /// <summary>Lower-case words of four letters or more.</summary>
    private static HashSet<string> Words(string title) =>
        [.. title.ToLowerInvariant().Split([' ', ',', '.', ':', ';', '/', '-', '(', ')', '"', '\''], StringSplitOptions.RemoveEmptyEntries).Where(x => x.Length > 3)];

    /// <summary>Whose load the caller may see: themselves, their reports, and the people of projects where they may assign anyone (Team Lead, PM, Org Admin).</summary>
    private async Task<IReadOnlyList<MemberInfo>> VisiblePeopleAsync(WorkQueries.Scope scope, Guid? projectId, CancellationToken ct)
    {
        var members = await orgs.GetMembersAsync(ct);
        var seen = new HashSet<Guid> { me.UserId };
        seen.UnionWith(DashboardQueries.Reports(members, me.UserId, indirect: true));
        var inProject = new HashSet<Guid>();
        // shortcut: one people query per project; add a bulk read when orgs pass ~50 projects.
        foreach (var p in scope.Projects.Where(p => p.Id == projectId || (projectId is null && p.Permissions.Contains(Permissions.TicketAssignAny))))
        {
            var people = (await projects.GetPeopleAsync(p.Id, ct)).Where(x => x.Active && x.Role != ProjectRole.Viewer).Select(x => x.UserId).ToList();
            inProject.UnionWith(people);
            if (p.Permissions.Contains(Permissions.TicketAssignAny))
            {
                seen.UnionWith(people);
            }
        }

        return [.. members.Where(m => seen.Contains(m.UserId) && (projectId is null || inProject.Contains(m.UserId)))];
    }

    /// <summary>One project's calendar and focus, or the org's calendar with the default focus.</summary>
    private async Task<Calendar> CalendarAsync(Guid? projectId, CancellationToken ct)
    {
        if (projectId is { } id)
        {
            var r = await projects.GetSprintRulesAsync(id, ct);
            return new Calendar(r.WorkingDays, r.Holidays, r.FocusFactor, r.Today);
        }

        var o = await orgs.GetCalendarAsync(ct);
        return new Calendar([.. o.WorkingDays.Select(d => (DayOfWeek)d)], o.Holidays, Capacity.DefaultFocus, time.TodayIn(o.TimeZone));
    }

    /// <summary>Open tickets of these people in the visible projects, with hours left.</summary>
    private async Task<List<Item>> ItemsAsync(WorkQueries.Scope scope, List<Guid> userIds, CancellationToken ct) =>
        (await scope.Open(db.Tickets).Where(t => t.AssigneeUserId != null && userIds.Contains(t.AssigneeUserId.Value) && t.Type != TicketType.Epic && (t.SprintId != null || t.DueDate != null))
            .Select(t => new { t.Id, t.ProjectId, t.Number, t.Title, t.AssigneeUserId, t.SprintId, t.DueDate, t.Hours, Logged = db.TimeEntries.Where(e => e.TicketId == t.Id).Sum(e => (int?)e.Minutes) ?? 0 })
            .ToListAsync(ct))
        .Select(t => new Item(t.Id, t.ProjectId, t.Number, t.Title, t.AssigneeUserId!.Value, t.SprintId, t.DueDate, t.Hours is { } h ? Math.Max(0, h - (t.Logged / 60m)) : null)).ToList();

    /// <summary>Loads the sprints of the tickets and their projects' calendars.</summary>
    private async Task<Spread> SpreadAsync(IEnumerable<Item> items, CancellationToken ct)
    {
        var list = items.ToList();
        var sprintIds = list.Where(i => i.SprintId is not null).Select(i => i.SprintId!.Value).Distinct().ToList();
        var sprints = await db.Sprints.AsNoTracking().Where(s => sprintIds.Contains(s.Id) && s.Status != SprintStatus.Completed).ToDictionaryAsync(s => s.Id, ct);
        var rules = new Dictionary<Guid, Calendar>();
        foreach (var id in list.Select(i => i.ProjectId).Distinct())
        {
            rules[id] = await CalendarAsync(id, ct);
        }

        return new Spread(sprints, rules);
    }

    /// <summary>Decides how much of a ticket falls into a period.</summary>
    internal sealed class Spread(IReadOnlyDictionary<Guid, Sprint> sprints, IReadOnlyDictionary<Guid, Calendar> calendars)
    {
        private readonly Dictionary<Guid, List<DateOnly>> _days = [];

        /// <summary>Share (0 to 1) of the ticket's remaining work in the period.</summary>
        public decimal Share(Item i, DateOnly from, DateOnly to)
        {
            var c = calendars[i.ProjectId];
            if (i.SprintId is { } sid && sprints.TryGetValue(sid, out var s))
            {
                if (!_days.TryGetValue(sid, out var days))
                {
                    days = [.. SprintCalendar.WorkingDates(s.StartDate > c.Today ? s.StartDate : c.Today, s.EndDate, c.WorkingDays, c.Holidays)];
                    _days[sid] = days = days.Count > 0 ? days : [c.Today > s.StartDate ? c.Today : s.StartDate]; // an overrun sprint is due now
                }

                return (decimal)days.Count(d => d >= from && d <= to) / days.Count;
            }

            return i.DueDate is { } due && (due > c.Today ? due : c.Today) is var day && day >= from && day <= to ? 1 : 0;
        }

        /// <summary>Why the ticket is in the period.</summary>
        public string Why(Item i) => i.SprintId is { } sid && sprints.TryGetValue(sid, out var s) ? s.Name : $"Due {i.DueDate:d MMM}";
    }

    /// <summary>One person's load in a period.</summary>
    private static Load LoadOf(IEnumerable<Item> items, Spread spread, decimal weeklyHours, Calendar c, IReadOnlyList<Leave> leave, DateOnly from, DateOnly to)
    {
        var inPeriod = items.Select(i => (i.Remaining, Share: spread.Share(i, from, to))).Where(x => x.Share > 0).ToList();
        var start = from > c.Today ? from : c.Today;
        var days = Capacity.Days(start, to, c.WorkingDays, c.Holidays, leave);
        var available = Capacity.Hours(days, weeklyHours, c.WorkingDays.Count, c.Focus);
        var planned = Math.Round(inPeriod.Sum(x => (x.Remaining ?? 0) * x.Share), 1);
        return new Load(planned, available, Capacity.Percent(planned, available), Capacity.Days(start, to, c.WorkingDays, c.Holidays, []) - days, inPeriod.Count(x => x.Remaining is null));
    }
}
