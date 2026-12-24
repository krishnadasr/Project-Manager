using Microsoft.EntityFrameworkCore;
using Platform;
using Projects.Application;
using Projects.Domain;
using Tickets.Domain;
using Tickets.Infrastructure;

namespace Tickets.Application;

public enum DashboardScope
{
    /// <summary>Every project the user can see.</summary>
    Portfolio,
    /// <summary>One project.</summary>
    Project,
    /// <summary>Only tickets assigned to the user.</summary>
    Mine,
    /// <summary>Everyone under the user in the manager line (direct and indirect reports).</summary>
    Team,
    /// <summary>The user's direct reports only.</summary>
    Reports,
}

/// <summary>One row of the dashboard Projects card.</summary>
/// <param name="Id">Project id.</param>
/// <param name="Key">Project key.</param>
/// <param name="Name">Project name.</param>
/// <param name="ToDo">Tickets to do.</param>
/// <param name="InFlight">Tickets in progress.</param>
/// <param name="Done">Tickets done.</param>
/// <param name="Blocked">Blocked tickets.</param>
/// <param name="Overdue">Tickets past their due date.</param>
/// <param name="Health">Latest health score; null = not enough data or not computed yet.</param>
/// <param name="HealthBand">Healthy, At risk, Off track or NoData; null = not computed yet.</param>
public sealed record ProjectSummary(Guid Id, string Key, string Name, int ToDo, int InFlight, int Done, int Blocked, int Overdue, int? Health, string? HealthBand);

/// <summary>Tickets in one status.</summary>
/// <param name="Name">Status name.</param>
/// <param name="Category">To do, in progress or done.</param>
/// <param name="Count">How many.</param>
public sealed record StatusCount(string Name, StatusCategory Category, int Count);

/// <summary>One person's open work.</summary>
/// <param name="UserId">The person; null for unassigned.</param>
/// <param name="Name">Display name.</param>
/// <param name="Open">Open tickets.</param>
/// <param name="Points">Open story points.</param>
/// <param name="Overdue">Tickets past their due date.</param>
/// <param name="Blocked">Blocked open tickets.</param>
/// <param name="SprintPoints">Open points in active sprints.</param>
/// <param name="SprintHours">Open hours in active sprints.</param>
public sealed record PersonLoad(Guid? UserId, string Name, int Open, decimal Points, int Overdue, int Blocked, decimal SprintPoints, decimal SprintHours);

/// <summary>Open blocked tickets in one age bucket.</summary>
/// <param name="Label">E.g. "1–3 days".</param>
/// <param name="Count">How many.</param>
public sealed record AgeBucket(string Label, int Count);

/// <summary>One dashboard activity line.</summary>
/// <param name="TicketId">The ticket.</param>
/// <param name="Key">Ticket key, e.g. "MA-142".</param>
/// <param name="Title">Ticket title.</param>
/// <param name="ActorName">Who did it.</param>
/// <param name="Kind">"Created" or "Changed".</param>
/// <param name="Changes">Field changes.</param>
/// <param name="At">When it happened.</param>
public sealed record ActivityItem(Guid TicketId, string Key, string Title, string ActorName, string Kind, List<FieldChange> Changes, DateTimeOffset At);

/// <summary>Super Dashboard (FR-8, beta widgets). Health score, burn-up, cycle time and milestones come in January.</summary>
/// <param name="Scope">Portfolio, Mine or Project.</param>
/// <param name="Projects">Projects counted.</param>
/// <param name="Open">Open tickets.</param>
/// <param name="Blocked">Blocked tickets.</param>
/// <param name="OldestBlockedDays">Days the oldest block has lasted.</param>
/// <param name="Overdue">Tickets past their due date.</param>
/// <param name="DueThisWeek">Open tickets due in the next 7 days.</param>
/// <param name="UnassignedDueThisWeek">Of those, how many have no assignee.</param>
/// <param name="DoneThisWeek">Tickets finished in the last 7 days.</param>
/// <param name="ProjectRows">Projects card rows.</param>
/// <param name="Statuses">Tickets per status.</param>
/// <param name="BlockedList">Blocked tickets, oldest first.</param>
/// <param name="DueList">Tickets due soon.</param>
/// <param name="Workload">Open work per person.</param>
/// <param name="Activity">Recent changes.</param>
/// <param name="BlockedAges">Open blocked tickets by how long they have been blocked.</param>
/// <param name="People">People in a Team or Reports scope (0 otherwise).</param>
/// <param name="HasReports">True when someone reports to the user (shows the My team / My reports tabs).</param>
public sealed record Dashboard(
    DashboardScope Scope, int Projects, int Open, int Blocked, int OldestBlockedDays, int Overdue, int DueThisWeek, int UnassignedDueThisWeek,
    int DoneThisWeek, IReadOnlyList<ProjectSummary> ProjectRows, IReadOnlyList<StatusCount> Statuses, IReadOnlyList<WorkItem> BlockedList,
    IReadOnlyList<WorkItem> DueList, IReadOnlyList<PersonLoad> Workload, IReadOnlyList<ActivityItem> Activity,
    IReadOnlyList<AgeBucket> BlockedAges, int People, bool HasReports);

/// <summary>Reads only the projects the user can see (WorkQueries scope); the org filter applies underneath.</summary>
public sealed class DashboardQueries(TicketsDbContext db, WorkQueries work, IProjectsApi projectsApi, Orgs.Application.IOrgsApi orgs, ICurrentUser me)
{
    /// <summary>Rows shown in each dashboard list.</summary>
    private const int ListSize = 8;

    /// <summary>The tickets a scope covers, after every permission check.</summary>
    /// <param name="Scope">The projects the user can see.</param>
    /// <param name="Tickets">The tickets.</param>
    /// <param name="Members">Active people of the org.</param>
    /// <param name="People">The user's reports, in a Team or Reports scope.</param>
    internal sealed record Filtered(WorkQueries.Scope Scope, IQueryable<Ticket> Tickets, IReadOnlyList<Orgs.Application.MemberInfo> Members, IReadOnlyCollection<Guid> People);

    /// <summary>Null when the project or team is not there for this user (→ 404).</summary>
    /// <param name="scope">Whose work.</param>
    /// <param name="projectId">The project, for the Project scope.</param>
    /// <param name="teamId">Only this team's work.</param>
    /// <param name="ct">Cancels the request.</param>
    internal async Task<Filtered?> FilterAsync(DashboardScope scope, Guid? projectId, Guid? teamId, CancellationToken ct)
    {
        if (scope == DashboardScope.Project && projectId is null) return null;
        var s = await work.ScopeAsync(ct, scope == DashboardScope.Project ? projectId : null);
        if (scope == DashboardScope.Project && s.Projects.Count == 0) return null;

        var ids = s.ProjectIds;
        var userId = me.UserId;
        var all = db.Tickets.Where(t => ids.Contains(t.ProjectId));
        if (scope == DashboardScope.Mine) all = all.Where(t => t.AssigneeUserId == userId);

        // Manager line (FR-2.3), checked here on the server: only tickets assigned to the user's reports count.
        var members = await orgs.GetMembersAsync(ct);
        var people = scope is DashboardScope.Team or DashboardScope.Reports ? Reports(members, userId, scope == DashboardScope.Team) : [];
        if (scope is DashboardScope.Team or DashboardScope.Reports)
        {
            var ids2 = people.Select(p => (Guid?)p).ToList();
            all = all.Where(t => ids2.Contains(t.AssigneeUserId));
        }

        if (teamId is { } tid)
        {
            if (await orgs.GetTeamAsync(tid, ct) is not { } team) return null;
            var teamIds = team.Select(p => (Guid?)p).ToList();
            all = all.Where(t => teamIds.Contains(t.AssigneeUserId));
        }

        return new Filtered(s, all, members, people);
    }

    /// <summary>Null when a Project scope names a project the user can't see (→ 404).</summary>
    /// <param name="scope">Portfolio, Mine or Project.</param>
    /// <param name="projectId">The project, for the Project scope.</param>
    /// <param name="today">Today's date in the user's time zone.</param>
    /// <param name="ct">Cancels the request.</param>
    public async Task<Dashboard?> GetAsync(DashboardScope scope, Guid? projectId, DateOnly today, CancellationToken ct, Guid? teamId = null)
    {
        if (await FilterAsync(scope, projectId, teamId, ct) is not { } f) return null;
        var (s, all, members, people) = f;
        var ids = s.ProjectIds;
        var userId = me.UserId;

        // shortcut: one slim row per ticket, counted in memory; move to SQL GROUP BY when an org passes ~20k tickets.
        var rows = await all.Select(t => new { t.Id, t.ProjectId, t.Number, t.Title, t.StatusId, t.AssigneeUserId, t.Points, t.Hours, t.SprintId, t.DueDate, t.BlockedAt })
            .ToListAsync(ct);
        var category = (Guid statusId) => s.Status(statusId)?.Category ?? StatusCategory.ToDo;
        var open = rows.Where(r => category(r.StatusId) != StatusCategory.Done).ToList();
        var weekEnd = today.AddDays(7);
        var blocked = open.Where(r => r.BlockedAt is not null).ToList();
        var overdue = open.Where(r => r.DueDate < today).ToList();
        var dueWeek = open.Where(r => r.DueDate >= today && r.DueDate < weekEnd).ToList();

        var health = (await db.ProjectHealth.AsNoTracking().Where(h => ids.Contains(h.ProjectId) && h.Day >= today.AddDays(-2)).ToListAsync(ct))
            .GroupBy(h => h.ProjectId).ToDictionary(g => g.Key, g => g.MaxBy(h => h.Day)!);
        var projects = s.Projects.Select(p =>
        {
            var mine = rows.Where(r => r.ProjectId == p.Id).ToList();
            // Count(c): this project's tickets whose status is in category c.
            int Count(StatusCategory c) => mine.Count(r => category(r.StatusId) == c);
            return new ProjectSummary(p.Id, p.Key, p.Name, Count(StatusCategory.ToDo), Count(StatusCategory.InProgress), Count(StatusCategory.Done),
                mine.Count(r => r.BlockedAt is not null && category(r.StatusId) != StatusCategory.Done),
                mine.Count(r => r.DueDate < today && category(r.StatusId) != StatusCategory.Done),
                health.GetValueOrDefault(p.Id)?.Score, health.GetValueOrDefault(p.Id)?.Band);
        }).ToList();

        // Custom statuses with the same name add up across projects.
        var statuses = rows.GroupBy(r => s.Status(r.StatusId)?.Name ?? "—", StringComparer.OrdinalIgnoreCase)
            .Select(g => (Info: s.Status(g.First().StatusId), Count: g.Count()))
            .OrderBy(x => x.Info?.Category).ThenBy(x => x.Info?.Position)
            .Select(x => new StatusCount(x.Info?.Name ?? "—", x.Info?.Category ?? StatusCategory.ToDo, x.Count)).ToList();

        var listIds = blocked.OrderBy(r => r.BlockedAt).Take(ListSize).Select(r => r.Id)
            .Concat(overdue.Concat(dueWeek).OrderBy(r => r.DueDate).Take(ListSize).Select(r => r.Id)).ToList();
        var full = await db.Tickets.Where(t => listIds.Contains(t.Id)).ToDictionaryAsync(t => t.Id, ct);
        var blockedList = blocked.OrderBy(r => r.BlockedAt).Take(ListSize).Select(r => s.Item(full[r.Id])).ToList();
        var dueList = overdue.Concat(dueWeek).OrderBy(r => r.DueDate).Take(ListSize).Select(r => s.Item(full[r.Id])).ToList();

        var names = new Dictionary<Guid, string>();
        foreach (var p in s.Projects)
            foreach (var person in await projectsApi.GetPeopleAsync(p.Id, ct)) names[person.UserId] = person.Name;
        foreach (var m in members) names.TryAdd(m.UserId, m.Name);
        var activeSprints = (await db.Sprints.Where(x => ids.Contains(x.ProjectId) && x.Status == SprintStatus.Active).Select(x => x.Id).ToListAsync(ct)).ToHashSet();
        var workload = open.GroupBy(r => r.AssigneeUserId)
            .Select(g =>
            {
                var sprint = g.Where(r => r.SprintId is { } sid && activeSprints.Contains(sid)).ToList();
                return new PersonLoad(g.Key, g.Key is { } u ? names.GetValueOrDefault(u, "Former member") : "Unassigned",
                    g.Count(), g.Sum(r => r.Points ?? 0), g.Count(r => r.DueDate < today), g.Count(r => r.BlockedAt is not null),
                    sprint.Sum(r => r.Points ?? 0), sprint.Sum(r => r.Hours ?? 0));
            })
            // Team scopes list every report, also those with nothing open.
            .Concat(people.Where(p => open.All(r => r.AssigneeUserId != p)).Select(p => new PersonLoad(p, names.GetValueOrDefault(p, "Former member"), 0, 0, 0, 0, 0, 0)))
            .OrderBy(p => p.UserId is null).ThenByDescending(p => p.Open).ToList();

        var keyOf = rows.ToDictionary(r => r.Id, r => (Key: $"{s.Projects.First(p => p.Id == r.ProjectId).Key}-{r.Number}", r.Title));
        var recent = await db.Activity.Where(a => all.Any(t => t.Id == a.TicketId)).OrderByDescending(a => a.At).Take(ListSize).ToListAsync(ct);
        var activity = recent.Select(a => new ActivityItem(a.TicketId, keyOf[a.TicketId].Key, keyOf[a.TicketId].Title, a.ActorName, a.Kind, a.Changes, a.At))
            .ToList();

        // Done this week = first finished in the last 7 days and still done: the same list the number opens (InsightMetric.Done).
        var weekStart = today.AddDays(-6);
        var finished = await all.Where(t => db.TicketFlow.Any(x => x.TicketId == t.Id && x.DoneDay >= weekStart)).Select(t => t.StatusId).ToListAsync(ct);
        var doneThisWeek = finished.Count(x => category(x) == StatusCategory.Done);

        var now = DateTimeOffset.UtcNow;
        int Aged(double from, double to) => blocked.Count(r => (now - r.BlockedAt!.Value).TotalDays is var d && d >= from && d < to);
        List<AgeBucket> ages = [new("Under 1 day", Aged(0, 1)), new("1–3 days", Aged(1, 3)), new("3–7 days", Aged(3, 7)), new("Over 7 days", Aged(7, double.MaxValue))];
        return new Dashboard(
            scope, s.Projects.Count, open.Count, blocked.Count,
            blocked.Count == 0 ? 0 : (int)(now - blocked.Min(r => r.BlockedAt!.Value)).TotalDays,
            overdue.Count, dueWeek.Count, dueWeek.Count(r => r.AssigneeUserId is null), doneThisWeek,
            projects, statuses, blockedList, dueList, workload, activity,
            ages, people.Count, members.Any(m => m.ReportsToUserId == userId));
    }

    /// <summary>The user's direct reports, or with <paramref name="indirect"/> everyone below them in the manager line.</summary>
    /// <param name="members">Org members with their managers.</param>
    /// <param name="managerId">The signed-in user.</param>
    /// <param name="indirect">True to walk the whole line down.</param>
    public static IReadOnlyCollection<Guid> Reports(IReadOnlyList<Orgs.Application.MemberInfo> members, Guid managerId, bool indirect)
    {
        var found = new HashSet<Guid>();
        var next = new Queue<Guid>([managerId]);
        while (next.TryDequeue(out var m))
        {
            foreach (var r in members.Where(x => x.ReportsToUserId == m && x.UserId != managerId && found.Add(x.UserId)))
            {
                if (indirect) next.Enqueue(r.UserId);
            }
        }

        return found;
    }
}
