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
    /// <summary>A watched (or assigned) ticket changed status.</summary>
    StatusChanged,
    /// <summary>A blocked ticket escalated to the user (FR-7.2).</summary>
    Escalated,
    /// <summary>The user's ticket is due within a day.</summary>
    DueSoon,
    /// <summary>The user's ticket is past its due date.</summary>
    Overdue,
    /// <summary>A test run was assigned to the user.</summary>
    RunAssigned,
    /// <summary>QA failed the user's ticket.</summary>
    QaFailed,
    /// <summary>A teammate posted their standup (digest only).</summary>
    Standup,
    /// <summary>Several updates on one ticket within a few minutes, shown as one item.</summary>
    Updates,
}

/// <summary>How a notification reaches the user (FR-10.1).</summary>
public enum Channel
{
    /// <summary>The bell.</summary>
    InApp,
    /// <summary>An email right away.</summary>
    Email,
    /// <summary>The daily digest email.</summary>
    Digest,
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
    /// <summary>What happened.</summary>
    public NotificationKind Kind { get; init; }

    /// <summary>The outbox message that caused it.</summary>
    public Guid SourceId { get; init; }

    /// <summary>Ticket it is about (the run or standup id for those kinds).</summary>
    public Guid TicketId { get; init; }
    /// <summary>Ticket key, e.g. MA-142 (the project key for runs).</summary>
    public required string TicketKey { get; init; }
    /// <summary>Ticket title at the time (run name, standup day).</summary>
    public required string TicketTitle { get; init; }
    /// <summary>Who caused it.</summary>
    public required string ActorName { get; init; }
    /// <summary>Extra text: comment excerpt, blocked reason, new status.</summary>
    public string? Text { get; set; }
    /// <summary>App path to open instead of the ticket (test runs).</summary>
    public string? Path { get; init; }
    /// <summary>Events folded into this item (Updates).</summary>
    public int Count { get; set; } = 1;
    /// <summary>Shown in the bell (off when the user turned in-app off, or it was folded into an Updates item).</summary>
    public bool InApp { get; set; } = true;
    /// <summary>Waiting for the next daily digest.</summary>
    public bool DigestPending { get; set; }
    /// <summary>When it happened (an Updates item moves to its latest event).</summary>
    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;
    /// <summary>When the user read it; null while unread.</summary>
    public DateTimeOffset? ReadAt { get; set; }
}

/// <summary>A user's notification settings in an org (FR-10.1). No row = defaults.</summary>
public sealed class NotificationSettings : IOrgScoped
{
    /// <summary>Org (tenant) that owns this row.</summary>
    public Guid OrgId { get; set; }
    /// <summary>The user.</summary>
    public Guid UserId { get; init; }
    /// <summary>"Kind.Channel" pairs that are on; null = <see cref="NotificationPrefs.Defaults"/>.</summary>
    public List<string>? Enabled { get; set; }
    /// <summary>IANA time zone, from the user's browser; null = the default.</summary>
    public string? TimeZone { get; set; }
    /// <summary>Working weekdays (0 = Sunday); digests go out only on these.</summary>
    public List<int> WorkingDays { get; set; } = [1, 2, 3, 4, 5];
    /// <summary>When My Day offers "Write today's update"; null = off (FR-9.4).</summary>
    public TimeOnly? StandupAt { get; set; } = new(17, 30);
    /// <summary>Local date of the last digest sent (one a day).</summary>
    public DateOnly? LastDigestOn { get; set; }
}

/// <summary>The preference grid and its defaults: email only for mentions, assignments and escalations.</summary>
public static class NotificationPrefs
{
    /// <summary>Default time zone for users who never sent one (the owner's, like projects).</summary>
    public const string DefaultTimeZone = "Asia/Kolkata";

    /// <summary>Kinds in the grid, with their label and the channels they can use.</summary>
    public static readonly IReadOnlyList<(NotificationKind Kind, string Label, Channel[] Channels)> Grid =
    [
        (NotificationKind.Assigned, "Assigned to me", [Channel.InApp, Channel.Email, Channel.Digest]),
        (NotificationKind.Mention, "Mentioned", [Channel.InApp, Channel.Email, Channel.Digest]),
        (NotificationKind.StatusChanged, "Status changed on a watched ticket", [Channel.InApp, Channel.Email, Channel.Digest]),
        (NotificationKind.Blocked, "My ticket was blocked", [Channel.InApp, Channel.Email, Channel.Digest]),
        (NotificationKind.Escalated, "Blocker escalated to me", [Channel.InApp, Channel.Email, Channel.Digest]),
        (NotificationKind.DueSoon, "Due soon (24 h)", [Channel.InApp, Channel.Email, Channel.Digest]),
        (NotificationKind.Overdue, "Overdue", [Channel.InApp, Channel.Email, Channel.Digest]),
        (NotificationKind.RunAssigned, "Test run assigned to me", [Channel.InApp, Channel.Email, Channel.Digest]),
        (NotificationKind.QaFailed, "QA failed on my ticket", [Channel.InApp, Channel.Email, Channel.Digest]),
        (NotificationKind.Standup, "My team's standup updates", [Channel.Digest]),
    ];

    /// <summary>Defaults: in-app for everything in the bell; email for mentions, assignments and escalations; digest for due dates and standups.</summary>
    public static readonly IReadOnlySet<string> Defaults = new HashSet<string>(
        Grid.Where(g => g.Kind != NotificationKind.Standup).Select(g => Key(g.Kind, Channel.InApp))
            .Concat(new[] { NotificationKind.Mention, NotificationKind.Assigned, NotificationKind.Escalated }.Select(k => Key(k, Channel.Email)))
            .Concat(new[] { NotificationKind.DueSoon, NotificationKind.Overdue, NotificationKind.Standup }.Select(k => Key(k, Channel.Digest))));

    /// <summary>"Kind.Channel".</summary>
    /// <param name="kind">The kind.</param>
    /// <param name="channel">The channel.</param>
    public static string Key(NotificationKind kind, Channel channel) => $"{kind}.{channel}";

    /// <summary>True when the user gets this kind on this channel.</summary>
    /// <param name="settings">Their settings row, or null for defaults.</param>
    /// <param name="kind">The kind.</param>
    /// <param name="channel">The channel.</param>
    public static bool On(NotificationSettings? settings, NotificationKind kind, Channel channel) =>
        (settings?.Enabled is { } on ? on.Contains(Key(kind, channel)) : Defaults.Contains(Key(kind, channel)))
        && Grid.Any(g => g.Kind == kind && g.Channels.Contains(channel));
}

/// <summary>Batching and digest timing, from configuration section <c>Notifications</c>.</summary>
public sealed class NotificationRules
{
    /// <summary>Local hour the daily digest goes out.</summary>
    public int DigestHour { get; set; } = 8;
    /// <summary>More than this many unread items on one ticket inside the window fold into one.</summary>
    public int BatchOver { get; set; } = 5;
    /// <summary>The batching window in minutes.</summary>
    public int BatchWindowMinutes { get; set; } = 10;
}
