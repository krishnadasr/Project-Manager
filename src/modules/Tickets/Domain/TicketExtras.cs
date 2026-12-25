using Platform;

namespace Tickets.Domain;

/// <summary>Which ticket types may sit under which (FR-4.1): Epic &gt; Story/Task/Bug &gt; Sub-task.</summary>
public static class TicketHierarchy
{
    /// <summary>Error text when <paramref name="child"/> may not have this parent, else null.</summary>
    /// <param name="child">The child's type.</param>
    /// <param name="parent">The parent's type; null when there is no parent.</param>
    public static string? Error(TicketType child, TicketType? parent) => child switch
    {
        TicketType.Epic when parent is not null => "An epic can't sit under another ticket.",
        TicketType.SubTask when parent is not (TicketType.Story or TicketType.Task or TicketType.Bug) => "A sub-task needs a parent story, task or bug in this project.",
        TicketType.Story or TicketType.Task or TicketType.Bug when parent is not (null or TicketType.Epic) => "Stories, tasks and bugs can sit only under an epic.",
        _ => null,
    };
}

public enum LinkType
{
    /// <summary>Related work (both sides read "relates to").</summary>
    Relates,
    /// <summary>This ticket duplicates the other.</summary>
    Duplicates,
    /// <summary>The other ticket duplicates this one.</summary>
    DuplicatedBy,
    /// <summary>This ticket blocks the other.</summary>
    Blocks,
    /// <summary>The other ticket blocks this one.</summary>
    BlockedBy,
}

/// <summary>One side of a ticket link (FR-4.3). Every link is stored twice, once from each side, so each ticket lists its own.</summary>
public sealed class TicketLink : IOrgScoped
{
    /// <summary>Link id.</summary>
    public Guid Id { get; init; } = Guid.CreateVersion7();
    /// <summary>Org (tenant) that owns this row.</summary>
    public Guid OrgId { get; set; }
    /// <summary>The ticket this side belongs to.</summary>
    public Guid TicketId { get; init; }
    /// <summary>The linked ticket.</summary>
    public Guid OtherTicketId { get; init; }
    /// <summary>How this ticket relates to the other.</summary>
    public LinkType Type { get; init; }
    /// <summary>When it was linked.</summary>
    public DateTimeOffset CreatedAt { get; init; } = DateTimeOffset.UtcNow;

    /// <summary>The type the other side gets.</summary>
    /// <param name="type">This side's type.</param>
    public static LinkType Reverse(LinkType type) => type switch
    {
        LinkType.Duplicates => LinkType.DuplicatedBy,
        LinkType.DuplicatedBy => LinkType.Duplicates,
        LinkType.Blocks => LinkType.BlockedBy,
        LinkType.BlockedBy => LinkType.Blocks,
        _ => type,
    };
}

/// <summary>A checklist line inside a ticket (FR-4.4).</summary>
public sealed class ChecklistItem : IOrgScoped
{
    /// <summary>Item id.</summary>
    public Guid Id { get; init; } = Guid.CreateVersion7();
    /// <summary>Org (tenant) that owns this row.</summary>
    public Guid OrgId { get; set; }
    /// <summary>The ticket.</summary>
    public Guid TicketId { get; init; }
    /// <summary>What to do.</summary>
    public required string Text { get; set; }
    /// <summary>Ticked.</summary>
    public bool Done { get; set; }
    /// <summary>Order (lower = higher up).</summary>
    public double Rank { get; set; }
}

/// <summary>Someone watching a ticket (FR-4.6). Reviewer = asked to review it (My Day "reviews requested").</summary>
public sealed class TicketWatcher : IOrgScoped
{
    /// <summary>Org (tenant) that owns this row.</summary>
    public Guid OrgId { get; set; }
    /// <summary>The ticket.</summary>
    public Guid TicketId { get; init; }
    /// <summary>The watcher.</summary>
    public Guid UserId { get; init; }
    /// <summary>Asked to review the ticket.</summary>
    public bool Reviewer { get; set; }
}

/// <summary>An old KEY-n of a ticket moved to another project; the old key still opens it.</summary>
public sealed class TicketKeyAlias : IOrgScoped
{
    /// <summary>Org (tenant) that owns this row.</summary>
    public Guid OrgId { get; set; }
    /// <summary>The old project.</summary>
    public Guid ProjectId { get; init; }
    /// <summary>The old number.</summary>
    public int Number { get; init; }
    /// <summary>The ticket now.</summary>
    public Guid TicketId { get; init; }
}

/// <summary>Event: tickets were cloned (Files copies the attachment links).</summary>
/// <param name="FromTicketId">The original.</param>
/// <param name="ToTicketId">The copy.</param>
public sealed record TicketCloned(Guid FromTicketId, Guid ToTicketId);

/// <summary>Event: tickets moved to another project (Comments and Files follow).</summary>
/// <param name="TicketIds">The moved tickets (a ticket and its sub-tasks).</param>
/// <param name="ToProjectId">The new project.</param>
public sealed record TicketsMoved(List<Guid> TicketIds, Guid ToProjectId);

public enum MilestoneType
{
    /// <summary>A target date for a set of tickets.</summary>
    Milestone,
    /// <summary>A shipped version, optionally with a tag.</summary>
    Release,
}

public enum MilestoneStatus
{
    /// <summary>Not started.</summary>
    Planned,
    /// <summary>Being worked on.</summary>
    Active,
    /// <summary>Shipped (releases).</summary>
    Released,
    /// <summary>Finished.</summary>
    Done,
    /// <summary>Target date passed while planned or active. Never stored: worked out when read.</summary>
    Missed,
}

/// <summary>A project milestone or release (FR-3.4). Lives in Tickets, like sprints, because its progress is over tickets.</summary>
public sealed class Milestone : IOrgScoped
{
    /// <summary>Milestone id.</summary>
    public Guid Id { get; init; } = Guid.CreateVersion7();
    /// <summary>Org (tenant) that owns this row.</summary>
    public Guid OrgId { get; set; }
    /// <summary>The project.</summary>
    public Guid ProjectId { get; init; }
    /// <summary>Name, e.g. "Beta" or "v2.1".</summary>
    public required string Name { get; set; }
    /// <summary>What it is for.</summary>
    public string? Description { get; set; }
    /// <summary>Target date.</summary>
    public DateOnly? TargetDate { get; set; }
    /// <summary>Planned, active, released or done (Missed is never stored).</summary>
    public MilestoneStatus Status { get; set; }
    /// <summary>Milestone or release.</summary>
    public MilestoneType Type { get; set; }
    /// <summary>Release version tag, e.g. "v2.1.0".</summary>
    public string? VersionTag { get; set; }
    /// <summary>When it was created.</summary>
    public DateTimeOffset CreatedAt { get; init; } = DateTimeOffset.UtcNow;

    /// <summary>Status as shown: Missed when the target date passed while still planned or active.</summary>
    /// <param name="today">Today in the user's time zone.</param>
    public MilestoneStatus ShownStatus(DateOnly today) =>
        Status is MilestoneStatus.Planned or MilestoneStatus.Active && TargetDate < today ? MilestoneStatus.Missed : Status;
}

/// <summary>A private to-do (FR-9.5). Only its owner ever reads it: every query filters by <see cref="UserId"/>.</summary>
public sealed class Todo : IOrgScoped
{
    /// <summary>To-do id.</summary>
    public Guid Id { get; init; } = Guid.CreateVersion7();
    /// <summary>Org (tenant) that owns this row.</summary>
    public Guid OrgId { get; set; }
    /// <summary>The owner, the only person who sees it.</summary>
    public Guid UserId { get; init; }
    /// <summary>What to do.</summary>
    public required string Title { get; set; }
    /// <summary>Due date.</summary>
    public DateOnly? DueDate { get; set; }
    /// <summary>When it was ticked off; null while open.</summary>
    public DateTimeOffset? DoneAt { get; set; }
    /// <summary>When it was created.</summary>
    public DateTimeOffset CreatedAt { get; init; } = DateTimeOffset.UtcNow;
}

public enum MyDayBucket
{
    /// <summary>Do today.</summary>
    Today,
    /// <summary>Do this week.</summary>
    ThisWeek,
    /// <summary>Later.</summary>
    Later,
}

/// <summary>A user's own plan for one My Day item (ticket, to-do or mention): pin, order, and this week's bucket (FR-9.2, 9.3).</summary>
public sealed class MyDayPlan : IOrgScoped
{
    /// <summary>Org (tenant) that owns this row.</summary>
    public Guid OrgId { get; set; }
    /// <summary>The user.</summary>
    public Guid UserId { get; init; }
    /// <summary>Ticket, to-do or notification id.</summary>
    public Guid ItemId { get; init; }
    /// <summary>Pinned to the top.</summary>
    public bool Pinned { get; set; }
    /// <summary>Order among pinned items (lower = higher).</summary>
    public double? Order { get; set; }
    /// <summary>Bucket picked by the user; applies only in <see cref="Week"/>.</summary>
    public MyDayBucket? Bucket { get; set; }
    /// <summary>Monday of the week the bucket was picked in (the user's time zone). Buckets reset when the week changes.</summary>
    public DateOnly? Week { get; set; }
}

/// <summary>
/// A saved view (FR-5.4): name, view type and the filter as a URL query (also holds columns and swimlanes).
/// Private = only the owner sees it; shared = everyone who can open the project. Opening one never widens access: tickets still come from permission-checked queries.
/// </summary>
public sealed class SavedView : IOrgScoped
{
    /// <summary>Row id.</summary>
    public Guid Id { get; init; } = Guid.CreateVersion7();
    /// <summary>Org (tenant) that owns this row.</summary>
    public Guid OrgId { get; set; }
    /// <summary>The project (the first one, when the filter covers several).</summary>
    public Guid ProjectId { get; set; }
    /// <summary>More projects the filter covers.</summary>
    public List<Guid> AlsoProjectIds { get; set; } = [];
    /// <summary>Who saved it.</summary>
    public Guid OwnerUserId { get; init; }
    /// <summary>Name.</summary>
    public required string Name { get; set; }
    /// <summary>board, list, table, calendar or timeline; "filter" opens on the Filters page.</summary>
    public required string Kind { get; set; }
    /// <summary>Filter, columns and swimlanes as a URL query ("assignee=me&amp;lanes=priority").</summary>
    public required string Query { get; set; }
    /// <summary>Shared with everyone who can open one of its projects.</summary>
    public bool Shared { get; set; }
    /// <summary>Shared with these people. They still need access to one of its projects.</summary>
    public List<Guid> SharedWith { get; set; } = [];
    /// <summary>When it was saved.</summary>
    public DateTimeOffset CreatedAt { get; init; } = DateTimeOffset.UtcNow;
}

/// <summary>
/// A label offered in the project's ticket forms. Tickets keep their labels as text, so a label typed on a ticket (or imported) needs no row here:
/// the project's list is these rows plus every label in use.
/// </summary>
public sealed class ProjectLabel : IOrgScoped
{
    /// <summary>Org (tenant) that owns this row.</summary>
    public Guid OrgId { get; set; }
    /// <summary>The project.</summary>
    public Guid ProjectId { get; init; }
    /// <summary>The label, lower case like on tickets.</summary>
    public required string Name { get; init; }
}
