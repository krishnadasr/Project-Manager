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
    /// <summary>All points in the sprint, done or not (burn-up scope line).</summary>
    public decimal TotalPoints { get; set; }
    /// <summary>All hours in the sprint, done or not.</summary>
    public decimal TotalHours { get; set; }
}

/// <summary>Event: a sprint started or completed (the health score is recomputed).</summary>
/// <param name="ProjectId">The project.</param>
public sealed record SprintChanged(Guid ProjectId);

/// <summary>Project health score for one day (project time zone); the latest row is what dashboards show, the rest is the trend.</summary>
public sealed class ProjectHealth : IOrgScoped
{
    /// <summary>The project.</summary>
    public Guid ProjectId { get; init; }
    /// <summary>The day, in the project's time zone.</summary>
    public DateOnly Day { get; init; }
    /// <summary>Org (tenant) that owns this row.</summary>
    public Guid OrgId { get; set; }
    /// <summary>0 to 100; null = not enough data yet.</summary>
    public int? Score { get; set; }
    /// <summary>Healthy, At risk, Off track or NoData.</summary>
    public required string Band { get; set; }
    /// <summary>The deduction lines.</summary>
    public List<Application.HealthLine> Lines { get; set; } = [];
    /// <summary>When it was computed.</summary>
    public DateTimeOffset ComputedAt { get; set; }
}
