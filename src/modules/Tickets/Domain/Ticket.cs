using Platform;

namespace Tickets.Domain;

public enum TicketType
{
    Story,
    Task,
    Bug,
    SubTask,
}

public enum Priority
{
    Low,
    Medium,
    High,
    Urgent,
}

public enum Severity
{
    Minor,
    Major,
    Critical,
    Blocker,
}

public sealed class Ticket : IOrgScoped
{
    public Guid Id { get; init; } = Guid.CreateVersion7();
    public Guid OrgId { get; set; }
    public Guid ProjectId { get; init; }

    /// <summary>Per project, from <see cref="TicketCounter"/>. Shown as KEY-Number.</summary>
    public int Number { get; init; }

    public TicketType Type { get; set; }
    public Guid? ParentId { get; set; }
    public required string Title { get; set; }

    /// <summary>Light rich text (HTML). Rendered only through Angular's sanitizer.</summary>
    public string? Description { get; set; }

    public Guid StatusId { get; set; }

    /// <summary>Order inside a board column (lower = higher up). New tickets get their number, so they go to the bottom.</summary>
    public double Rank { get; set; }

    public Guid? AssigneeUserId { get; set; }
    public Priority Priority { get; set; } = Priority.Medium;
    public decimal? Points { get; set; }
    public decimal? Hours { get; set; }
    public List<string> Labels { get; set; } = [];
    public DateOnly? DueDate { get; set; }

    // Bug fields
    public string? Steps { get; set; }
    public string? Expected { get; set; }
    public string? Actual { get; set; }
    public string? Environment { get; set; }
    public Severity? Severity { get; set; }

    // Blocked flag (FR-7): a reason, optionally the ticket that blocks this one.
    public string? BlockedReason { get; set; }
    public Guid? BlockedByTicketId { get; set; }
    public DateTimeOffset? BlockedAt { get; set; }

    public Guid ReporterUserId { get; init; }
    public DateTimeOffset CreatedAt { get; init; } = DateTimeOffset.UtcNow;
    public DateTimeOffset UpdatedAt { get; set; } = DateTimeOffset.UtcNow;
}

/// <summary>Last ticket number per project; bumped atomically with INSERT … ON CONFLICT DO UPDATE … RETURNING.</summary>
public sealed class TicketCounter : IOrgScoped
{
    public Guid ProjectId { get; init; }
    public Guid OrgId { get; set; }
    public int Last { get; set; }
}

/// <summary>Activity log entry, written from outbox events. Id = outbox message id, so replays don't duplicate.</summary>
public sealed class TicketActivity : IOrgScoped
{
    public Guid Id { get; init; }
    public Guid OrgId { get; set; }
    public Guid TicketId { get; init; }
    public required string ActorName { get; init; }
    public required string Kind { get; init; }
    public List<FieldChange> Changes { get; init; } = [];
    public DateTimeOffset At { get; init; }
}

public sealed record FieldChange(string Field, string? From, string? To);

public sealed record TicketCreated(Guid TicketId, Guid ProjectId, string ActorName, DateTimeOffset At);

/// <summary>Someone else assigned the ticket to <paramref name="AssigneeUserId"/> (Notifications listens).</summary>
public sealed record TicketAssigned(Guid TicketId, string Key, string Title, Guid AssigneeUserId, Guid ActorUserId, string ActorName, DateTimeOffset At);

/// <summary>Someone marked the ticket blocked (Notifications tells the assignee).</summary>
public sealed record TicketBlocked(Guid TicketId, string Key, string Title, Guid? AssigneeUserId, Guid ActorUserId, string ActorName, string Reason, DateTimeOffset At);

public sealed record TicketChanged(Guid TicketId, string ActorName, DateTimeOffset At, List<FieldChange> Changes);

/// <summary>QA states live in the project's workflow by name (FR-7). shortcut: matched by status name; a "QA" status category when workflows get custom types.</summary>
public static class QaStates
{
    /// <summary>True for the "Ready for QA" status.</summary>
    /// <param name="statusName">Status name.</param>
    public static bool IsReadyForQa(string statusName) => statusName.Equals("Ready for QA", StringComparison.OrdinalIgnoreCase);

    /// <summary>True for the "In review" status.</summary>
    /// <param name="statusName">Status name.</param>
    public static bool IsInReview(string statusName) => statusName.Equals("In review", StringComparison.OrdinalIgnoreCase);

    /// <summary>Where a failed ticket goes: "In progress", else the first in-progress status that isn't a QA or review step.</summary>
    /// <param name="statuses">The project's live statuses.</param>
    public static Projects.Application.StatusInfo? BackToWork(IReadOnlyList<Projects.Application.StatusInfo> statuses) =>
        statuses.FirstOrDefault(s => s.Name.Equals("In progress", StringComparison.OrdinalIgnoreCase))
        ?? statuses.FirstOrDefault(s => s.Category == Projects.Domain.StatusCategory.InProgress && !IsReadyForQa(s.Name) && !IsInReview(s.Name));
}
