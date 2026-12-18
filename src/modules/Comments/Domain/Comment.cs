using Platform;

namespace Comments.Domain;

/// <summary>A comment on a ticket. Plain text; @mentions are stored as user ids (project members only).</summary>
public sealed class Comment : IOrgScoped
{
    /// <summary>Comment id.</summary>
    public Guid Id { get; init; } = Guid.CreateVersion7();
    /// <summary>Org (tenant) that owns this row.</summary>
    public Guid OrgId { get; set; }
    /// <summary>Project of the ticket.</summary>
    public Guid ProjectId { get; init; }
    /// <summary>Ticket the comment is on.</summary>
    public Guid TicketId { get; init; }
    /// <summary>Who wrote it.</summary>
    public Guid AuthorUserId { get; init; }
    /// <summary>Author's name when written.</summary>
    public required string AuthorName { get; init; }
    /// <summary>Comment text; empty once deleted.</summary>
    public required string Body { get; set; }
    /// <summary>User ids mentioned with @.</summary>
    public List<Guid> Mentions { get; set; } = [];
    /// <summary>When it was posted.</summary>
    public DateTimeOffset CreatedAt { get; init; } = DateTimeOffset.UtcNow;
    /// <summary>When it was last edited.</summary>
    public DateTimeOffset? EditedAt { get; set; }

    /// <summary>Soft delete: the thread shows "Comment deleted".</summary>
    public DateTimeOffset? DeletedAt { get; set; }
}

/// <summary>A new comment. <paramref name="Mentioned"/> are project members other than the author (Notifications listens).</summary>
/// <param name="CommentId">The comment.</param>
/// <param name="TicketId">The ticket.</param>
/// <param name="TicketKey">Ticket key, e.g. MA-142.</param>
/// <param name="TicketTitle">Ticket title.</param>
/// <param name="AuthorUserId">Who wrote it.</param>
/// <param name="AuthorName">Author's name.</param>
/// <param name="Excerpt">Start of the comment text.</param>
/// <param name="Mentioned">Mentioned user ids.</param>
/// <param name="At">When it was posted.</param>
public sealed record CommentAdded(
    Guid CommentId, Guid TicketId, string TicketKey, string TicketTitle, Guid AuthorUserId, string AuthorName, string Excerpt, List<Guid> Mentioned, DateTimeOffset At);
