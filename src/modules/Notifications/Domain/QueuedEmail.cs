using Platform;

namespace Notifications.Domain;

public enum EmailStatus
{
    /// <summary>Waiting (first try or a retry after <see cref="QueuedEmail.NotBefore"/>).</summary>
    Pending,
    /// <summary>Handed to the provider.</summary>
    Sent,
    /// <summary>Every retry failed; kept for the operator, never dropped silently.</summary>
    Failed,
}

/// <summary>
/// One email in the rate-limited send queue (platform-wide, like the waitlist: sign-up mail has no org yet, so no OrgId).
/// The body is cleared once sent, so verify and reset links don't stay in the database.
/// </summary>
public sealed class QueuedEmail
{
    /// <summary>Row id (UUID v7: time-ordered).</summary>
    public Guid Id { get; init; } = Guid.CreateVersion7();
    /// <summary>Recipient.</summary>
    public required string To { get; init; }
    /// <summary>Org it was sent for (its admins see it in the Admin console); null for account mail such as sign-up and password reset.</summary>
    public Guid? OrgId { get; init; }
    /// <summary>Subject line.</summary>
    public required string Subject { get; init; }
    /// <summary>Plain-text body; empty once sent.</summary>
    public required string Body { get; set; }
    /// <summary>Send order.</summary>
    public EmailPriority Priority { get; init; }
    /// <summary>State.</summary>
    public EmailStatus Status { get; set; }
    /// <summary>Failed tries so far.</summary>
    public int Attempts { get; set; }
    /// <summary>Earliest send time (digest spread, retry backoff).</summary>
    public DateTimeOffset NotBefore { get; set; }
    /// <summary>When it was queued.</summary>
    public DateTimeOffset CreatedAt { get; init; }
    /// <summary>When the provider accepted it.</summary>
    public DateTimeOffset? SentAt { get; set; }
    /// <summary>Last provider error.</summary>
    public string? Error { get; set; }
}
