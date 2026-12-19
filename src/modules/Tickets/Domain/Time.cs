using Platform;

namespace Tickets.Domain;

/// <summary>Time logged on a ticket (light time tracking, FR-7.3). Owners edit their own; the PM edits anyone's.</summary>
public sealed class TimeEntry : IOrgScoped
{
    /// <summary>Entry id.</summary>
    public Guid Id { get; init; } = Guid.CreateVersion7();
    /// <summary>Org (tenant) that owns this row.</summary>
    public Guid OrgId { get; set; }
    /// <summary>The ticket's project.</summary>
    public Guid ProjectId { get; init; }
    /// <summary>The ticket.</summary>
    public Guid TicketId { get; init; }
    /// <summary>Who worked.</summary>
    public Guid UserId { get; init; }
    /// <summary>Their name when logged.</summary>
    public required string UserName { get; init; }
    /// <summary>The day worked.</summary>
    public DateOnly Day { get; set; }
    /// <summary>Duration in minutes (1 to 1440).</summary>
    public int Minutes { get; set; }
    /// <summary>Optional note.</summary>
    public string? Note { get; set; }
    /// <summary>When it was logged.</summary>
    public DateTimeOffset CreatedAt { get; init; } = DateTimeOffset.UtcNow;
}

/// <summary>A running start/stop timer: one per user, stored on the server so it survives a reload.</summary>
public sealed class RunningTimer : IOrgScoped
{
    /// <summary>Org (tenant) that owns this row.</summary>
    public Guid OrgId { get; set; }
    /// <summary>Whose timer.</summary>
    public Guid UserId { get; init; }
    /// <summary>The ticket.</summary>
    public Guid TicketId { get; init; }
    /// <summary>The ticket's project.</summary>
    public Guid ProjectId { get; init; }
    /// <summary>When it started.</summary>
    public DateTimeOffset StartedAt { get; init; } = DateTimeOffset.UtcNow;
}
