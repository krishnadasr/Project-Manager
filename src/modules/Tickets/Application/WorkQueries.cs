using Microsoft.EntityFrameworkCore;
using Platform;
using Projects.Application;
using Projects.Domain;
using Tickets.Domain;
using Tickets.Infrastructure;

namespace Tickets.Application;

/// <summary>A ticket row in My Day and the dashboard.</summary>
/// <param name="Id">Ticket id.</param>
/// <param name="Key">Ticket key, e.g. "MA-142".</param>
/// <param name="Title">Ticket title.</param>
/// <param name="Type">Ticket type.</param>
/// <param name="ProjectId">The project.</param>
/// <param name="ProjectName">Project name.</param>
/// <param name="Status">Status name.</param>
/// <param name="Priority">Priority.</param>
/// <param name="DueDate">Due date.</param>
/// <param name="Points">Story points.</param>
/// <param name="BlockedReason">Why it is blocked.</param>
/// <param name="BlockedAt">When it was blocked.</param>
public sealed record WorkItem(
    Guid Id, string Key, string Title, TicketType Type, Guid ProjectId, string ProjectName, string Status, Priority Priority,
    DateOnly? DueDate, decimal? Points, string? BlockedReason, DateTimeOffset? BlockedAt);

/// <summary>My Day (FR-7): each of my open tickets appears once, in the first section that fits. Ready for QA lists the projects where I test.</summary>
/// <param name="Blocked">Blocked tickets.</param>
/// <param name="Due">Due today or late.</param>
/// <param name="InReview">In review.</param>
/// <param name="ReadyForQa">Waiting for me to test.</param>
/// <param name="Open">Everything else open.</param>
public sealed record MyDay(IReadOnlyList<WorkItem> Blocked, IReadOnlyList<WorkItem> Due, IReadOnlyList<WorkItem> InReview, IReadOnlyList<WorkItem> ReadyForQa, IReadOnlyList<WorkItem> Open);

/// <summary>Pulse strip counts.</summary>
/// <param name="Blocked">Blocked tickets.</param>
/// <param name="Overdue">Tickets past their due date.</param>
/// <param name="DueToday">Tickets due today.</param>
public sealed record Pulse(int Blocked, int Overdue, int DueToday);

/// <summary>Cross-project reads for the signed-in user. Only projects they can see; the org filter applies underneath.</summary>
public sealed class WorkQueries(TicketsDbContext db, IProjectsApi projectsApi, ICurrentUser me)
{
    /// <summary>Most tickets read for one My Day.</summary>
    private const int Cap = 300;

    /// <summary>The signed-in user's open tickets split into My Day sections.</summary>
    /// <param name="today">Today's date in the user's time zone.</param>
    /// <param name="ct">Cancels the request.</param>
    public async Task<MyDay> MyDayAsync(DateOnly today, CancellationToken ct)
    {
        var scope = await ScopeAsync(ct);
        var userId = me.UserId;
        var mine = await scope.Open(db.Tickets).Where(t => t.AssigneeUserId == userId)
            .OrderBy(t => t.DueDate == null).ThenBy(t => t.DueDate).ThenByDescending(t => t.Priority).Take(Cap).ToListAsync(ct);

        var testerReady = scope.Projects.Where(p => p.Role == ProjectRole.Tester)
            .SelectMany(p => p.Statuses).Where(s => QaStates.IsReadyForQa(s.Name)).Select(s => s.Id).ToList();
        var ready = await db.Tickets.Where(t => testerReady.Contains(t.StatusId)).OrderBy(t => t.UpdatedAt).Take(100).ToListAsync(ct);

        var blocked = mine.Where(t => t.BlockedReason is not null).ToList();
        var due = mine.Except(blocked).Where(t => t.DueDate <= today).ToList();
        var review = mine.Except(blocked).Except(due).Where(t => QaStates.IsInReview(scope.StatusName(t.StatusId))).ToList();
        var open = mine.Except(blocked).Except(due).Except(review).Where(t => !ready.Contains(t)).ToList();
        return new MyDay(scope.Items(blocked), scope.Items(due), scope.Items(review), scope.Items(ready), scope.Items(open));
    }

    /// <summary>Counts for the Pulse strip across every project the user can see (FR-8.1).</summary>
    /// <param name="today">Today's date in the user's time zone.</param>
    /// <param name="ct">Cancels the request.</param>
    public async Task<Pulse> PulseAsync(DateOnly today, CancellationToken ct)
    {
        var open = (await ScopeAsync(ct)).Open(db.Tickets);
        return new Pulse(
            await open.CountAsync(t => t.BlockedReason != null, ct),
            await open.CountAsync(t => t.DueDate < today, ct),
            await open.CountAsync(t => t.DueDate == today, ct));
    }

    /// <summary>Loads the projects the user can see (optionally just one).</summary>
    /// <param name="ct">Cancels the request.</param>
    /// <param name="projectId">Limit to this project; null for all.</param>
    internal async Task<Scope> ScopeAsync(CancellationToken ct, Guid? projectId = null)
    {
        var projects = (await projectsApi.GetVisibleProjectsAsync(ct)).Where(p => projectId is null || p.Id == projectId).ToList();
        return new Scope(projects);
    }

    internal sealed class Scope(IReadOnlyList<VisibleProject> projects)
    {
        /// <summary>Statuses of the visible projects, by id.</summary>
        private readonly Dictionary<Guid, StatusInfo> _statuses = projects.SelectMany(p => p.Statuses).ToDictionary(s => s.Id);
        /// <summary>Visible projects, by id.</summary>
        private readonly Dictionary<Guid, VisibleProject> _projects = projects.ToDictionary(p => p.Id);

        /// <summary>The visible projects.</summary>
        public IReadOnlyList<VisibleProject> Projects => projects;

        /// <summary>Ids of the visible projects.</summary>
        public List<Guid> ProjectIds => [.. _projects.Keys];

        /// <summary>Ids of every Done-category status.</summary>
        public List<Guid> DoneIds => [.. _statuses.Values.Where(s => s.Category == StatusCategory.Done).Select(s => s.Id)];

        /// <summary>A status by id, or null.</summary>
        /// <param name="id">Status id.</param>
        public StatusInfo? Status(Guid id) => _statuses.GetValueOrDefault(id);

        /// <summary>A status name, or "—" when unknown.</summary>
        /// <param name="id">Status id.</param>
        public string StatusName(Guid id) => _statuses.TryGetValue(id, out var s) ? s.Name : "—";

        /// <summary>A project name, or "—" when unknown.</summary>
        /// <param name="id">Project id.</param>
        public string ProjectName(Guid id) => _projects.TryGetValue(id, out var p) ? p.Name : "—";

        /// <summary>Not-done tickets of the visible projects.</summary>
        /// <param name="tickets">The ticket query to filter.</param>
        public IQueryable<Ticket> Open(IQueryable<Ticket> tickets)
        {
            var (ids, done) = (ProjectIds, DoneIds);
            return tickets.Where(t => ids.Contains(t.ProjectId) && !done.Contains(t.StatusId));
        }

        /// <summary>Ticket row to a list item with its KEY-n, project and status names.</summary>
        /// <param name="t">The ticket.</param>
        public WorkItem Item(Ticket t) =>
            new(t.Id, $"{_projects[t.ProjectId].Key}-{t.Number}", t.Title, t.Type, t.ProjectId, ProjectName(t.ProjectId), StatusName(t.StatusId),
                t.Priority, t.DueDate, t.Points, t.BlockedReason, t.BlockedAt);

        /// <summary>Many tickets to list items.</summary>
        /// <param name="tickets">The tickets.</param>
        public List<WorkItem> Items(IEnumerable<Ticket> tickets) => [.. tickets.Select(Item)];
    }
}
