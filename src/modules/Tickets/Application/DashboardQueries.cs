using Microsoft.EntityFrameworkCore;
using Platform;
using Projects.Application;
using Projects.Domain;
using Tickets.Domain;
using Tickets.Infrastructure;

namespace Tickets.Application;

public enum DashboardScope
{
    Portfolio,
    Project,
    Mine,
}

public sealed record ProjectSummary(Guid Id, string Key, string Name, int ToDo, int InFlight, int Done, int Blocked, int Overdue);

public sealed record StatusCount(string Name, StatusCategory Category, int Count);

public sealed record PersonLoad(Guid? UserId, string Name, int Open, decimal Points, int Overdue);

public sealed record ActivityItem(Guid TicketId, string Key, string Title, string ActorName, string Kind, List<FieldChange> Changes, DateTimeOffset At);

/// <summary>Super Dashboard (FR-8, beta widgets). Health score, burn-up, cycle time and milestones come in January.</summary>
public sealed record Dashboard(
    DashboardScope Scope, int Projects, int Open, int Blocked, int OldestBlockedDays, int Overdue, int DueThisWeek, int UnassignedDueThisWeek,
    int DoneThisWeek, IReadOnlyList<ProjectSummary> ProjectRows, IReadOnlyList<StatusCount> Statuses, IReadOnlyList<WorkItem> BlockedList,
    IReadOnlyList<WorkItem> DueList, IReadOnlyList<PersonLoad> Workload, IReadOnlyList<ActivityItem> Activity);

/// <summary>Reads only the projects the user can see (WorkQueries scope); the org filter applies underneath.</summary>
public sealed class DashboardQueries(TicketsDbContext db, WorkQueries work, IProjectsApi projectsApi, ICurrentUser me)
{
    private const int ListSize = 8;

    /// <summary>Null when a Project scope names a project the user can't see (→ 404).</summary>
    /// <param name="scope">Portfolio, Mine or Project.</param>
    /// <param name="projectId">The project, for the Project scope.</param>
    /// <param name="today">Today's date in the user's time zone.</param>
    /// <param name="ct">Cancels the request.</param>
    public async Task<Dashboard?> GetAsync(DashboardScope scope, Guid? projectId, DateOnly today, CancellationToken ct)
    {
        if (scope == DashboardScope.Project && projectId is null) return null;
        var s = await work.ScopeAsync(ct, scope == DashboardScope.Project ? projectId : null);
        if (scope == DashboardScope.Project && s.Projects.Count == 0) return null;

        var ids = s.ProjectIds;
        var userId = me.UserId;
        var all = db.Tickets.Where(t => ids.Contains(t.ProjectId));
        if (scope == DashboardScope.Mine) all = all.Where(t => t.AssigneeUserId == userId);

        // shortcut: one slim row per ticket, counted in memory; move to SQL GROUP BY when an org passes ~20k tickets.
        var rows = await all.Select(t => new { t.Id, t.ProjectId, t.Number, t.Title, t.StatusId, t.AssigneeUserId, t.Points, t.DueDate, t.BlockedAt })
            .ToListAsync(ct);
        var category = (Guid statusId) => s.Status(statusId)?.Category ?? StatusCategory.ToDo;
        var open = rows.Where(r => category(r.StatusId) != StatusCategory.Done).ToList();
        var weekEnd = today.AddDays(7);
        var blocked = open.Where(r => r.BlockedAt is not null).ToList();
        var overdue = open.Where(r => r.DueDate < today).ToList();
        var dueWeek = open.Where(r => r.DueDate >= today && r.DueDate < weekEnd).ToList();

        var projects = s.Projects.Select(p =>
        {
            var mine = rows.Where(r => r.ProjectId == p.Id).ToList();
            // Count(c): this project's tickets whose status is in category c.
            int Count(StatusCategory c) => mine.Count(r => category(r.StatusId) == c);
            return new ProjectSummary(p.Id, p.Key, p.Name, Count(StatusCategory.ToDo), Count(StatusCategory.InProgress), Count(StatusCategory.Done),
                mine.Count(r => r.BlockedAt is not null && category(r.StatusId) != StatusCategory.Done),
                mine.Count(r => r.DueDate < today && category(r.StatusId) != StatusCategory.Done));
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
        var workload = open.GroupBy(r => r.AssigneeUserId)
            .Select(g => new PersonLoad(g.Key, g.Key is { } u ? names.GetValueOrDefault(u, "Former member") : "Unassigned",
                g.Count(), g.Sum(r => r.Points ?? 0), g.Count(r => r.DueDate < today)))
            .OrderBy(p => p.UserId is null).ThenByDescending(p => p.Open).ToList();

        var keyOf = rows.ToDictionary(r => r.Id, r => (Key: $"{s.Projects.First(p => p.Id == r.ProjectId).Key}-{r.Number}", r.Title));
        var recent = await db.Activity.Where(a => all.Any(t => t.Id == a.TicketId)).OrderByDescending(a => a.At).Take(ListSize).ToListAsync(ct);
        var activity = recent.Select(a => new ActivityItem(a.TicketId, keyOf[a.TicketId].Key, keyOf[a.TicketId].Title, a.ActorName, a.Kind, a.Changes, a.At))
            .ToList();

        // Done this week = moved into a Done status in the last 7 days and still done.
        var since = DateTimeOffset.UtcNow.AddDays(-7);
        var doneNames = s.Projects.SelectMany(p => p.Statuses).Where(x => x.Category == StatusCategory.Done).Select(x => x.Name)
            .ToHashSet(StringComparer.OrdinalIgnoreCase);
        var moves = await db.Activity.Where(a => a.At >= since && a.Kind == "Changed" && all.Any(t => t.Id == a.TicketId))
            .Select(a => new { a.TicketId, a.Changes }).ToListAsync(ct);
        var doneNow = rows.Where(r => category(r.StatusId) == StatusCategory.Done).Select(r => r.Id).ToHashSet();
        var doneThisWeek = moves.Where(m => doneNow.Contains(m.TicketId) && m.Changes.Any(c => c.Field == "Status" && c.To is not null && doneNames.Contains(c.To)))
            .Select(m => m.TicketId).Distinct().Count();

        var now = DateTimeOffset.UtcNow;
        return new Dashboard(
            scope, s.Projects.Count, open.Count, blocked.Count,
            blocked.Count == 0 ? 0 : (int)(now - blocked.Min(r => r.BlockedAt!.Value)).TotalDays,
            overdue.Count, dueWeek.Count, dueWeek.Count(r => r.AssigneeUserId is null), doneThisWeek,
            projects, statuses, blockedList, dueList, workload, activity);
    }
}
