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
/// <param name="EscalationLevel">FR-7.2: 0, 1 or 2 (2 shows red on the Pulse strip and in Portfolio blockers).</param>
public sealed record WorkItem(
    Guid Id, string Key, string Title, TicketType Type, Guid ProjectId, string ProjectName, string Status, Priority Priority,
    DateOnly? DueDate, decimal? Points, string? BlockedReason, DateTimeOffset? BlockedAt, int EscalationLevel = 0);

/// <summary>My Day (FR-7): each of my open tickets appears once, in the first section that fits. Ready for QA lists the projects where I test.</summary>
/// <param name="Blocked">Blocked tickets.</param>
/// <param name="Due">Due today or late.</param>
/// <param name="InReview">In review.</param>
/// <param name="ReadyForQa">Waiting for me to test.</param>
/// <param name="Open">Everything else open.</param>
/// <param name="Items">FR-9: the combined, ranked list (assigned, reviews, QA, unread mentions, private to-dos) with buckets and pins.</param>
/// <param name="WeekStart">Monday of the user's current week (buckets reset after it).</param>
public sealed record MyDay(
    IReadOnlyList<WorkItem> Blocked, IReadOnlyList<WorkItem> Due, IReadOnlyList<WorkItem> InReview, IReadOnlyList<WorkItem> ReadyForQa, IReadOnlyList<WorkItem> Open,
    IReadOnlyList<MyDayItem> Items, DateOnly WeekStart);

/// <summary>Pulse strip counts.</summary>
/// <param name="Blocked">Blocked tickets.</param>
/// <param name="Overdue">Tickets past their due date.</param>
/// <param name="DueToday">Tickets due today.</param>
/// <param name="Escalated">Blocked tickets escalated to level 2 (shown red).</param>
public sealed record Pulse(int Blocked, int Overdue, int DueToday, int Escalated = 0);

/// <summary>Cross-project reads for the signed-in user. Only projects they can see; the org filter applies underneath.</summary>
public sealed class WorkQueries(TicketsDbContext db, IProjectsApi projectsApi, ICurrentUser me, IUnreadMentions mentions)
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

        // FR-9.1 reviews requested: In review tickets where I'm a reviewer (not my own work).
        var reviewIds = db.Watchers.Where(w => w.UserId == userId && w.Reviewer).Select(w => w.TicketId);
        var asked = (await scope.Open(db.Tickets).Where(t => reviewIds.Contains(t.Id) && t.AssigneeUserId != userId).Take(100).ToListAsync(ct))
            .Where(t => QaStates.IsInReview(scope.StatusName(t.StatusId))).ToList();
        // Unread mentions on tickets I can still see.
        var unread = await mentions.ForMeAsync(ct);
        var mentionIds = unread.Select(m => m.TicketId).ToList();
        var projectIds = scope.ProjectIds;
        var visible = (await db.Tickets.Where(t => mentionIds.Contains(t.Id) && projectIds.Contains(t.ProjectId)).Select(t => t.Id).ToListAsync(ct)).ToHashSet();
        // Private to-dos: always the caller's own (FR-9.5).
        var todos = await db.Todos.Where(x => x.UserId == userId && x.DoneAt == null).OrderBy(x => x.CreatedAt).Take(200).ToListAsync(ct);

        var items = mine.Select(t => scope.DayItem("Ticket", t))
            .Concat(asked.Select(t => scope.DayItem("Review", t)))
            .Concat(ready.Where(t => t.AssigneeUserId != userId).Select(t => scope.DayItem("Qa", t)))
            .Concat(unread.Where(m => visible.Contains(m.TicketId)).Select(m => new MyDayItem(
                "Mention", m.Id, m.TicketId, m.TicketKey, m.TicketTitle, null, null, Priority.Medium, null, null, null, null, $"{m.ActorName}: {m.Text}", null)))
            .Concat(todos.Select(x => new MyDayItem("Todo", x.Id, null, null, x.Title, null, null, Priority.Medium, x.DueDate, null, null, null, null, null)))
            .ToList();
        var ids = items.Select(i => i.Id).ToList();
        var plans = await db.MyDayPlans.Where(p => p.UserId == userId && ids.Contains(p.ItemId)).ToDictionaryAsync(p => p.ItemId, ct);

        return new MyDay(scope.Items(blocked), scope.Items(due), scope.Items(review), scope.Items(ready), scope.Items(open),
            MyDayPlanner.Plan(items, plans, today), MyDayPlanner.WeekStart(today));
    }

    /// <summary>Saves the user's pin, order or bucket for one My Day item. A bucket applies to the current week only.</summary>
    /// <param name="itemId">Ticket, notification or to-do id.</param>
    /// <param name="pinned">Pin (true) or unpin; null leaves it.</param>
    /// <param name="order">Order among pinned items; null leaves it.</param>
    /// <param name="bucket">Bucket for this week; null leaves it.</param>
    /// <param name="today">Today in the user's time zone.</param>
    /// <param name="ct">Cancels the request.</param>
    public async Task PlanAsync(Guid itemId, bool? pinned, double? order, MyDayBucket? bucket, DateOnly today, CancellationToken ct)
    {
        var plan = await db.MyDayPlans.FirstOrDefaultAsync(p => p.UserId == me.UserId && p.ItemId == itemId, ct);
        if (plan is null)
        {
            plan = new MyDayPlan { UserId = me.UserId, ItemId = itemId };
            db.MyDayPlans.Add(plan);
        }

        plan.Pinned = pinned ?? plan.Pinned;
        plan.Order = order ?? plan.Order;
        if (bucket is not null)
        {
            (plan.Bucket, plan.Week) = (bucket, MyDayPlanner.WeekStart(today));
        }

        await db.SaveChangesAsync(ct);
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
            await open.CountAsync(t => t.DueDate == today, ct),
            await open.CountAsync(t => t.BlockedReason != null && t.EscalationLevel >= 2, ct));
    }

    /// <summary>Loads the projects the user can see (optionally just one).</summary>
    /// <param name="ct">Cancels the request.</param>
    /// <param name="projectId">Limit to this project; null for all.</param>
    internal async Task<Scope> ScopeAsync(CancellationToken ct, Guid? projectId = null)
    {
        var visible = await projectsApi.GetVisibleProjectsAsync(ct);
        // Demo data stays out of org-wide numbers (FR-13.3). Until there is a real project it is all there is to show.
        return new Scope([.. visible.Where(p => projectId is null ? !p.IsSample || visible.All(x => x.IsSample) : p.Id == projectId)]);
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
                t.Priority, t.DueDate, t.Points, t.BlockedReason, t.BlockedAt, t.EscalationLevel);

        /// <summary>A ticket as a My Day item.</summary>
        /// <param name="kind">Ticket, Review or Qa.</param>
        /// <param name="t">The ticket.</param>
        public MyDayItem DayItem(string kind, Ticket t) =>
            new(kind, t.Id, t.Id, $"{_projects[t.ProjectId].Key}-{t.Number}", t.Title, ProjectName(t.ProjectId), StatusName(t.StatusId), t.Priority, t.DueDate, t.Points,
                t.BlockedReason, t.BlockedAt, null, QaStates.Done(_projects[t.ProjectId].Statuses)?.Id);

        /// <summary>Many tickets to list items.</summary>
        /// <param name="tickets">The tickets.</param>
        public List<WorkItem> Items(IEnumerable<Ticket> tickets) => [.. tickets.Select(Item)];
    }
}
