using Platform;

namespace Notifications.Domain;

public enum NotificationKind
{
    /// <summary>Someone @mentioned the user.</summary>
    Mention,
    /// <summary>A ticket was assigned to the user.</summary>
    Assigned,
    /// <summary>The user's ticket was marked blocked.</summary>
    Blocked,
}

/// <summary>One item in someone's bell. Written by outbox handlers; (SourceId, UserId) is unique, so replays don't duplicate.</summary>
public sealed class Notification : IOrgScoped
{
    /// <summary>Notification id.</summary>
    public Guid Id { get; init; } = Guid.CreateVersion7();
    /// <summary>Org (tenant) that owns this row.</summary>
    public Guid OrgId { get; set; }
    /// <summary>Who gets it.</summary>
    public Guid UserId { get; init; }
    /// <summary>Mention, assigned or blocked.</summary>
    public NotificationKind Kind { get; init; }

    /// <summary>The outbox message that caused it.</summary>
    public Guid SourceId { get; init; }

    /// <summary>Ticket it is about.</summary>
    public Guid TicketId { get; init; }
    /// <summary>Ticket key, e.g. MA-142.</summary>
    public required string TicketKey { get; init; }
    /// <summary>Ticket title at the time.</summary>
    public required string TicketTitle { get; init; }
    /// <summary>Who caused it.</summary>
    public required string ActorName { get; init; }
    /// <summary>Extra text: comment excerpt or blocked reason.</summary>
    public string? Text { get; init; }
    /// <summary>When it happened.</summary>
    public DateTimeOffset CreatedAt { get; init; } = DateTimeOffset.UtcNow;
    /// <summary>When the user read it; null while unread.</summary>
    public DateTimeOffset? ReadAt { get; set; }
}
