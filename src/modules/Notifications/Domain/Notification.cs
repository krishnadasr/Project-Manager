using Platform;

namespace Notifications.Domain;

public enum NotificationKind
{
    Mention,
    Assigned,
    Blocked,
}

/// <summary>One item in someone's bell. Written by outbox handlers; (SourceId, UserId) is unique, so replays don't duplicate.</summary>
public sealed class Notification : IOrgScoped
{
    public Guid Id { get; init; } = Guid.CreateVersion7();
    public Guid OrgId { get; set; }
    public Guid UserId { get; init; }
    public NotificationKind Kind { get; init; }

    /// <summary>The outbox message that caused it.</summary>
    public Guid SourceId { get; init; }

    public Guid TicketId { get; init; }
    public required string TicketKey { get; init; }
    public required string TicketTitle { get; init; }
    public required string ActorName { get; init; }
    public string? Text { get; init; }
    public DateTimeOffset CreatedAt { get; init; } = DateTimeOffset.UtcNow;
    public DateTimeOffset? ReadAt { get; set; }
}
