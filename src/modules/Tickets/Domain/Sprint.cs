using Platform;

namespace Tickets.Domain;

public enum SprintStatus
{
    /// <summary>Being planned; tickets can be added.</summary>
    Planned,
    /// <summary>Running. One per project in v1.</summary>
    Active,
    /// <summary>Finished; keeps its history, takes no tickets.</summary>
    Completed,
}

/// <summary>A time box of tickets in a project (FR-5). Lives in Tickets because it is planning over tickets (no cross-module joins).</summary>
public sealed class Sprint : IOrgScoped
{
    /// <summary>Sprint id.</summary>
    public Guid Id { get; init; } = Guid.CreateVersion7();
    /// <summary>Org (tenant) that owns this row.</summary>
    public Guid OrgId { get; set; }
    /// <summary>The project.</summary>
    public Guid ProjectId { get; init; }
    /// <summary>1, 2, 3 … per project; fills {n} in the name pattern.</summary>
    public int Number { get; init; }
    /// <summary>Name, e.g. "Sprint 5".</summary>
    public required string Name { get; set; }
    /// <summary>Sprint goal.</summary>
    public string? Goal { get; set; }
    /// <summary>First day.</summary>
    public DateOnly StartDate { get; set; }
    /// <summary>Last day (inclusive).</summary>
    public DateOnly EndDate { get; set; }
    /// <summary>Planned, active or completed.</summary>
    public SprintStatus Status { get; set; }
    /// <summary>Points in the sprint when it started.</summary>
    public decimal? CommittedPoints { get; set; }
    /// <summary>Hours in the sprint when it started.</summary>
    public decimal? CommittedHours { get; set; }
    /// <summary>Points done when it was completed.</summary>
    public decimal? DonePoints { get; set; }
    /// <summary>Unfinished tickets moved on when it was completed.</summary>
    public int? CarriedOver { get; set; }
    /// <summary>When it was started.</summary>
    public DateTimeOffset? StartedAt { get; set; }
    /// <summary>When it was completed.</summary>
    public DateTimeOffset? CompletedAt { get; set; }
    /// <summary>When it was created.</summary>
    public DateTimeOffset CreatedAt { get; init; } = DateTimeOffset.UtcNow;
}

/// <summary>Remaining work of an active sprint at the end of a day; written from ticket events (burndown "actual" line).</summary>
public sealed class SprintDay : IOrgScoped
{
    /// <summary>The sprint.</summary>
    public Guid SprintId { get; init; }
    /// <summary>The day (UTC).</summary>
    public DateOnly Day { get; init; }
    /// <summary>Org (tenant) that owns this row.</summary>
    public Guid OrgId { get; set; }
    /// <summary>Points not done yet.</summary>
    public decimal RemainingPoints { get; set; }
    /// <summary>Hours not done yet.</summary>
    public decimal RemainingHours { get; set; }
}
