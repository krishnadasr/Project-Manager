namespace Platform;

/// <summary>An unread @mention of the signed-in user.</summary>
/// <param name="Id">Notification id.</param>
/// <param name="TicketId">The ticket.</param>
/// <param name="TicketKey">Ticket key when it was sent.</param>
/// <param name="TicketTitle">Ticket title when it was sent.</param>
/// <param name="ActorName">Who mentioned them.</param>
/// <param name="Text">Comment excerpt.</param>
/// <param name="At">When it happened.</param>
public sealed record UnreadMention(Guid Id, Guid TicketId, string TicketKey, string TicketTitle, string ActorName, string? Text, DateTimeOffset At);

/// <summary>Unread mentions for My Day (FR-9.1). Implemented by Notifications, read by Tickets, so neither module references the other.</summary>
public interface IUnreadMentions
{
    /// <summary>The signed-in user's unread mentions, newest first (at most 50).</summary>
    /// <param name="ct">Cancels the request.</param>
    Task<IReadOnlyList<UnreadMention>> ForMeAsync(CancellationToken ct);
}
