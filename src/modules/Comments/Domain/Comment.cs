using Platform;

namespace Comments.Domain;

/// <summary>A comment on a ticket. Plain text; @mentions are stored as user ids (project members only).</summary>
public sealed class Comment : IOrgScoped
{
    public Guid Id { get; init; } = Guid.CreateVersion7();
    public Guid OrgId { get; set; }
    public Guid ProjectId { get; init; }
    public Guid TicketId { get; init; }
    public Guid AuthorUserId { get; init; }
    public required string AuthorName { get; init; }
    public required string Body { get; set; }
    public List<Guid> Mentions { get; set; } = [];
    public DateTimeOffset CreatedAt { get; init; } = DateTimeOffset.UtcNow;
    public DateTimeOffset? EditedAt { get; set; }

    /// <summary>Soft delete: the thread shows "Comment deleted".</summary>
    public DateTimeOffset? DeletedAt { get; set; }
}

/// <summary>A new comment. <paramref name="Mentioned"/> are project members other than the author (Notifications listens).</summary>
public sealed record CommentAdded(
    Guid CommentId, Guid TicketId, string TicketKey, string TicketTitle, Guid AuthorUserId, string AuthorName, string Excerpt, List<Guid> Mentioned, DateTimeOffset At);
