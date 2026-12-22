using Platform;

namespace Orgs.Domain;

/// <summary>A team of people (FR-2.2): a lead and members, used to fill projects and to filter pages. It grants no permissions.</summary>
public sealed class Team : IOrgScoped
{
    /// <summary>Team id.</summary>
    public Guid Id { get; init; } = Guid.CreateVersion7();
    /// <summary>Org (tenant) that owns this row.</summary>
    public Guid OrgId { get; set; }
    /// <summary>Team name.</summary>
    public required string Name { get; set; }
    /// <summary>The lead, if set (always a member).</summary>
    public Guid? LeadUserId { get; set; }
    /// <summary>When it was archived; null while live.</summary>
    public DateTimeOffset? ArchivedAt { get; set; }
}

/// <summary>Someone in a team.</summary>
public sealed class TeamMember : IOrgScoped
{
    /// <summary>Row id.</summary>
    public Guid Id { get; init; } = Guid.CreateVersion7();
    /// <summary>Org (tenant) that owns this row.</summary>
    public Guid OrgId { get; set; }
    /// <summary>The team.</summary>
    public Guid TeamId { get; init; }
    /// <summary>The person.</summary>
    public Guid UserId { get; init; }
}

/// <summary>Leave (FR-2.4). The reason is for the person only: no endpoint gives it to anyone else.</summary>
public sealed class TimeOff : IOrgScoped
{
    /// <summary>Row id.</summary>
    public Guid Id { get; init; } = Guid.CreateVersion7();
    /// <summary>Org (tenant) that owns this row.</summary>
    public Guid OrgId { get; set; }
    /// <summary>Who is away.</summary>
    public Guid UserId { get; init; }
    /// <summary>First day.</summary>
    public DateOnly StartDate { get; init; }
    /// <summary>Last day (inclusive).</summary>
    public DateOnly EndDate { get; init; }
    /// <summary>Half of each day only.</summary>
    public bool HalfDay { get; init; }
    /// <summary>Private note.</summary>
    public string? Reason { get; init; }
}

/// <summary>The org's logo. shortcut: small image in the database (256 KB); move to blob storage if it ever needs sizes.</summary>
public sealed class OrgLogo : IOrgScoped
{
    /// <summary>Largest logo.</summary>
    public const int MaxBytes = 256 * 1024;

    /// <summary>Row id.</summary>
    public Guid Id { get; init; } = Guid.CreateVersion7();
    /// <summary>Org (tenant) that owns this row (one logo each).</summary>
    public Guid OrgId { get; set; }
    /// <summary>image/png, image/jpeg or image/webp (from the bytes, not the upload's claim).</summary>
    public required string ContentType { get; set; }
    /// <summary>The image.</summary>
    public required byte[] Data { get; set; }
}

/// <summary>One audit log line (FR-12.2). Append-only: a database trigger refuses updates, and deletes other than the retention job's.</summary>
public sealed class AuditEntry : IOrgScoped
{
    /// <summary>Row id.</summary>
    public Guid Id { get; init; } = Guid.CreateVersion7();
    /// <summary>Org (tenant) that owns this row.</summary>
    public Guid OrgId { get; set; }
    /// <summary>When.</summary>
    public DateTimeOffset At { get; init; }
    /// <summary>Who; null for the system.</summary>
    public Guid? ActorUserId { get; init; }
    /// <summary>What (AuditActions).</summary>
    public required string Action { get; init; }
    /// <summary>The thing it was done to, if not a person.</summary>
    public string? Target { get; init; }
    /// <summary>The person it was done to.</summary>
    public Guid? TargetUserId { get; init; }
    /// <summary>More detail.</summary>
    public string? Detail { get; init; }
    /// <summary>IP address of the request.</summary>
    public string? Ip { get; init; }
    /// <summary>Browser of the request.</summary>
    public string? UserAgent { get; init; }
}

/// <summary>Published when a member changes their name (Projects keeps its seats in step).</summary>
/// <param name="UserId">The user.</param>
/// <param name="Name">The new name.</param>
public sealed record MemberRenamed(Guid UserId, string Name);

/// <summary>Published when the org calendar changes: projects that inherit it copy the new values.</summary>
/// <param name="TimeZone">IANA id.</param>
/// <param name="WorkingDays">Weekdays (0 = Sunday).</param>
/// <param name="Holidays">Days off.</param>
/// <param name="OldTimeZone">The time zone before the change.</param>
public sealed record OrgCalendarChanged(string TimeZone, IReadOnlyList<int> WorkingDays, IReadOnlyList<DateOnly> Holidays, string OldTimeZone);
