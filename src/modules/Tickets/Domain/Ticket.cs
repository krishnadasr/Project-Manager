using Platform;

namespace Tickets.Domain;

public enum TicketType
{
    /// <summary>A user-facing feature.</summary>
    Story,
    /// <summary>A piece of work.</summary>
    Task,
    /// <summary>Something broken.</summary>
    Bug,
    /// <summary>Part of another ticket.</summary>
    SubTask,
    /// <summary>A large piece of work: stories, tasks and bugs sit under it (FR-4.1).</summary>
    Epic,
}

public enum Priority
{
    /// <summary>Low priority.</summary>
    Low,
    /// <summary>Normal priority (default).</summary>
    Medium,
    /// <summary>High priority.</summary>
    High,
    /// <summary>Drop other work.</summary>
    Urgent,
}

public enum Severity
{
    /// <summary>Small issue, easy workaround.</summary>
    Minor,
    /// <summary>Important feature broken, workaround exists.</summary>
    Major,
    /// <summary>Core feature broken, no workaround.</summary>
    Critical,
    /// <summary>Stops work or release.</summary>
    Blocker,
}

public sealed class Ticket : IOrgScoped
{
    /// <summary>Ticket id.</summary>
    public Guid Id { get; init; } = Guid.CreateVersion7();
    /// <summary>Org (tenant) that owns this row.</summary>
    public Guid OrgId { get; set; }
    /// <summary>The project.</summary>
    public Guid ProjectId { get; set; }

    /// <summary>Per project, from <see cref="TicketCounter"/>. Shown as KEY-Number.</summary>
    public int Number { get; set; }

    /// <summary>Story, task, bug and so on.</summary>
    public TicketType Type { get; set; }
    /// <summary>Parent ticket: the story/task/bug of a sub-task, or the epic of a story/task/bug.</summary>
    public Guid? ParentId { get; set; }
    /// <summary>Short title.</summary>
    public required string Title { get; set; }

    /// <summary>Light rich text (HTML). Rendered only through Angular's sanitizer.</summary>
    public string? Description { get; set; }

    /// <summary>Current workflow status.</summary>
    public Guid StatusId { get; set; }

    /// <summary>The sprint it is planned in; null = backlog.</summary>
    public Guid? SprintId { get; set; }

    /// <summary>The milestone or release it belongs to (FR-3.4).</summary>
    public Guid? MilestoneId { get; set; }

    /// <summary>Order inside a board column and in the backlog (lower = higher up). New tickets get their number, so they go to the bottom.</summary>
    public double Rank { get; set; }

    /// <summary>Who it is assigned to.</summary>
    public Guid? AssigneeUserId { get; set; }
    /// <summary>Priority.</summary>
    public Priority Priority { get; set; } = Priority.Medium;
    /// <summary>Story points.</summary>
    public decimal? Points { get; set; }
    /// <summary>Estimated hours.</summary>
    public decimal? Hours { get; set; }
    /// <summary>Labels (lower case).</summary>
    public List<string> Labels { get; set; } = [];
    /// <summary>Due date.</summary>
    public DateOnly? DueDate { get; set; }
    /// <summary>Optional start date (timeline bars, FR-5.3); on or before the due date.</summary>
    public DateOnly? StartDate { get; set; }

    // Bug fields
    /// <summary>Bug: steps to reproduce.</summary>
    public string? Steps { get; set; }
    /// <summary>Bug: what should happen.</summary>
    public string? Expected { get; set; }
    /// <summary>Bug: what happens instead.</summary>
    public string? Actual { get; set; }
    /// <summary>Bug: where it happens (browser, device, version).</summary>
    public string? Environment { get; set; }
    /// <summary>Bug: how bad it is.</summary>
    public Severity? Severity { get; set; }

    // Blocked flag (FR-7): a reason, optionally the ticket that blocks this one.
    /// <summary>Why it is blocked; null when not blocked.</summary>
    public string? BlockedReason { get; set; }
    /// <summary>The ticket blocking this one, if any.</summary>
    public Guid? BlockedByTicketId { get; set; }
    /// <summary>When it was blocked.</summary>
    public DateTimeOffset? BlockedAt { get; set; }
    /// <summary>FR-7.2: 0, 1 (Team Lead told) or 2 (PM told) for the current blocked period; reset when blocked or unblocked.</summary>
    public int EscalationLevel { get; set; }

    // FR-15.5 cycle time (charts in Week 13): first time each happened.
    /// <summary>First linked commit.</summary>
    public DateTimeOffset? FirstCommitAt { get; set; }
    /// <summary>First linked PR opened (not draft).</summary>
    public DateTimeOffset? PrOpenedAt { get; set; }
    /// <summary>When its PRs counted as merged (all merged, or merged + closed).</summary>
    public DateTimeOffset? PrMergedAt { get; set; }
    /// <summary>First move to Verified.</summary>
    public DateTimeOffset? VerifiedAt { get; set; }

    /// <summary>Custom field values as JSON (field id → value), JSONB with a GIN index; null when none (FR-3.6).</summary>
    public string? Fields { get; set; }

    /// <summary>Who created it.</summary>
    public Guid ReporterUserId { get; set; }
    /// <summary>When it was created.</summary>
    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;
    /// <summary>The CSV import that created it (FR-12.3); undo deletes by this.</summary>
    public Guid? ImportId { get; set; }
    /// <summary>When it last changed.</summary>
    public DateTimeOffset UpdatedAt { get; set; } = DateTimeOffset.UtcNow;
}

/// <summary>Last ticket number per project; bumped atomically with INSERT … ON CONFLICT DO UPDATE … RETURNING.</summary>
public sealed class TicketCounter : IOrgScoped
{
    /// <summary>The project.</summary>
    public Guid ProjectId { get; init; }
    /// <summary>Org (tenant) that owns this row.</summary>
    public Guid OrgId { get; set; }
    /// <summary>Last number given out.</summary>
    public int Last { get; set; }
}

/// <summary>Activity log entry, written from outbox events. Id = outbox message id, so replays don't duplicate.</summary>
public sealed class TicketActivity : IOrgScoped
{
    /// <summary>Entry id (the outbox message id).</summary>
    public Guid Id { get; init; }
    /// <summary>Org (tenant) that owns this row.</summary>
    public Guid OrgId { get; set; }
    /// <summary>The ticket.</summary>
    public Guid TicketId { get; init; }
    /// <summary>Who made the change.</summary>
    public required string ActorName { get; init; }
    /// <summary>Their user id; null for automation and entries from before week 12.</summary>
    public Guid? ActorUserId { get; init; }
    /// <summary>"Created" or "Changed".</summary>
    public required string Kind { get; init; }
    /// <summary>Field changes (empty for Created).</summary>
    public List<FieldChange> Changes { get; init; } = [];
    /// <summary>When it happened.</summary>
    public DateTimeOffset At { get; init; }
}

/// <summary>One changed field in the activity log.</summary>
/// <param name="Field">Field name.</param>
/// <param name="From">Old value as text.</param>
/// <param name="To">New value as text.</param>
public sealed record FieldChange(string Field, string? From, string? To);

/// <summary>Event: a ticket was created.</summary>
/// <param name="TicketId">The ticket.</param>
/// <param name="ProjectId">The project.</param>
/// <param name="ActorName">Who did it.</param>
/// <param name="At">When it happened.</param>
/// <param name="ActorUserId">Their user id; null for automation.</param>
public sealed record TicketCreated(Guid TicketId, Guid ProjectId, string ActorName, DateTimeOffset At, Guid? ActorUserId = null);

/// <summary>Someone else assigned the ticket to <paramref name="AssigneeUserId"/> (Notifications listens).</summary>
/// <param name="TicketId">The ticket.</param>
/// <param name="Key">Ticket key, e.g. "MA-142".</param>
/// <param name="Title">Ticket title.</param>
/// <param name="AssigneeUserId">Assignee.</param>
/// <param name="ActorUserId">Who did it (user id).</param>
/// <param name="ActorName">Who did it.</param>
/// <param name="At">When it happened.</param>
public sealed record TicketAssigned(Guid TicketId, string Key, string Title, Guid AssigneeUserId, Guid ActorUserId, string ActorName, DateTimeOffset At);

/// <summary>Someone marked the ticket blocked (Notifications tells the assignee).</summary>
/// <param name="TicketId">The ticket.</param>
/// <param name="Key">Ticket key, e.g. "MA-142".</param>
/// <param name="Title">Ticket title.</param>
/// <param name="AssigneeUserId">Assignee.</param>
/// <param name="ActorUserId">Who did it (user id).</param>
/// <param name="ActorName">Who did it.</param>
/// <param name="Reason">Why it is blocked.</param>
/// <param name="At">When it happened.</param>
public sealed record TicketBlocked(Guid TicketId, string Key, string Title, Guid? AssigneeUserId, Guid ActorUserId, string ActorName, string Reason, DateTimeOffset At);

/// <summary>Event: ticket fields changed.</summary>
/// <param name="TicketId">The ticket.</param>
/// <param name="ActorName">Who did it.</param>
/// <param name="At">When it happened.</param>
/// <param name="Changes">Field changes.</param>
/// <param name="ActorUserId">Their user id; null for automation.</param>
public sealed record TicketChanged(Guid TicketId, string ActorName, DateTimeOffset At, List<FieldChange> Changes, Guid? ActorUserId = null);

/// <summary>QA states live in the project's workflow by name (FR-7). shortcut: matched by status name; a "QA" status category when workflows get custom types.</summary>
public static class QaStates
{
    /// <summary>True for the "Ready for QA" status.</summary>
    /// <param name="statusName">Status name.</param>
    public static bool IsReadyForQa(string statusName) => statusName.Equals("Ready for QA", StringComparison.OrdinalIgnoreCase);

    /// <summary>True for the "In QA" status (FR-14.4).</summary>
    /// <param name="statusName">Status name.</param>
    public static bool IsInQa(string statusName) => statusName.Equals("In QA", StringComparison.OrdinalIgnoreCase);

    /// <summary>True for the "Verified" status (FR-14.4).</summary>
    /// <param name="statusName">Status name.</param>
    public static bool IsVerified(string statusName) => statusName.Equals("Verified", StringComparison.OrdinalIgnoreCase);

    /// <summary>True for the "Reopened" status (FR-14.4).</summary>
    /// <param name="statusName">Status name.</param>
    public static bool IsReopened(string statusName) => statusName.Equals("Reopened", StringComparison.OrdinalIgnoreCase);

    /// <summary>True for the "In review" status.</summary>
    /// <param name="statusName">Status name.</param>
    public static bool IsInReview(string statusName) => statusName.Equals("In review", StringComparison.OrdinalIgnoreCase);

    /// <summary>Where "close" and "done" actions go: the status named Done, else the first Done-category one (Verified stays for QA).</summary>
    /// <param name="statuses">The project's live statuses.</param>
    public static Projects.Application.StatusInfo? Done(IReadOnlyList<Projects.Application.StatusInfo> statuses) =>
        statuses.FirstOrDefault(s => s.Category == Projects.Domain.StatusCategory.Done && s.Name.Equals("Done", StringComparison.OrdinalIgnoreCase))
        ?? statuses.FirstOrDefault(s => s.Category == Projects.Domain.StatusCategory.Done);

    /// <summary>Where a failed ticket goes: "In progress", else the first in-progress status that isn't a QA or review step.</summary>
    /// <param name="statuses">The project's live statuses.</param>
    public static Projects.Application.StatusInfo? BackToWork(IReadOnlyList<Projects.Application.StatusInfo> statuses) =>
        statuses.FirstOrDefault(s => s.Name.Equals("In progress", StringComparison.OrdinalIgnoreCase))
        ?? statuses.FirstOrDefault(s => s.Category == Projects.Domain.StatusCategory.InProgress && !IsReadyForQa(s.Name) && !IsInQa(s.Name) && !IsInReview(s.Name));
}
