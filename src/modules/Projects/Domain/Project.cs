using Platform;

namespace Projects.Domain;

public enum ProjectTemplate
{
    /// <summary>Scrum board: To do, Reopened, In progress, In review, Ready for QA, In QA, Verified, Done.</summary>
    Scrum,
    /// <summary>Continuous flow board, same statuses as Scrum.</summary>
    Kanban,
    /// <summary>Bug-focused board, same statuses as Scrum.</summary>
    BugTracking,
    /// <summary>To do, In progress, Done.</summary>
    Generic,
    /// <summary>Just To do and Done.</summary>
    Blank,
}

public enum Estimates
{
    /// <summary>Tickets take story points and hours.</summary>
    PointsAndHours,
    /// <summary>Story points only.</summary>
    PointsOnly,
    /// <summary>Hours only.</summary>
    HoursOnly,
}

public enum Visibility
{
    /// <summary>Everyone in the org can view; only members edit.</summary>
    Org,

    /// <summary>Private: members only.</summary>
    Members,
}

/// <summary>What happens to unfinished tickets when a sprint is completed (FR-5.5).</summary>
public enum CarryOverRule
{
    /// <summary>The complete-sprint dialog asks each time.</summary>
    Ask,
    /// <summary>Move them to the next planned sprint.</summary>
    NextSprint,
    /// <summary>Move them back to the backlog.</summary>
    Backlog,
}

/// <summary>Allowed story-point values (FR-3.8). Points stay numbers; T-shirt sizes map to points.</summary>
public enum PointScale
{
    /// <summary>1, 2, 3, 5, 8, 13.</summary>
    Fibonacci,
    /// <summary>1 to 10.</summary>
    Linear,
    /// <summary>XS 1, S 2, M 3, L 5, XL 8.</summary>
    TShirt,
}

public enum StatusCategory
{
    /// <summary>Not started.</summary>
    ToDo,
    /// <summary>Being worked on (includes review and QA).</summary>
    InProgress,
    /// <summary>Finished.</summary>
    Done,
}

public sealed class Project : IOrgScoped
{
    /// <summary>How long after archiving a project can be deleted for good.</summary>
    public static readonly TimeSpan DeleteAfter = TimeSpan.FromDays(30);

    /// <summary>Project id.</summary>
    public Guid Id { get; init; } = Guid.CreateVersion7();
    /// <summary>Org (tenant) that owns this row.</summary>
    public Guid OrgId { get; set; }
    /// <summary>Ticket key prefix, e.g. MA.</summary>
    public required string Key { get; set; }
    /// <summary>Project name.</summary>
    public required string Name { get; set; }
    /// <summary>Optional description.</summary>
    public string? Description { get; set; }
    /// <summary>Template it was created from.</summary>
    public ProjectTemplate Template { get; init; }
    /// <summary>Project lead.</summary>
    public Guid? LeadUserId { get; set; }
    /// <summary>Planned start.</summary>
    public DateOnly? StartDate { get; set; }
    /// <summary>Planned end.</summary>
    public DateOnly? TargetEnd { get; set; }
    /// <summary>Sprint length in weeks.</summary>
    public int SprintLengthWeeks { get; set; } = 2;
    /// <summary>Custom sprint length in days (3 to 42); null = use <see cref="SprintLengthWeeks"/>.</summary>
    public int? SprintCustomDays { get; set; }
    /// <summary>Day of the week new sprints start on.</summary>
    public DayOfWeek SprintStartDay { get; set; } = DayOfWeek.Monday;
    /// <summary>Working days (0 = Sunday … 6 = Saturday); Mon to Fri by default.</summary>
    public List<int> WorkingDays { get; set; } = [1, 2, 3, 4, 5];
    /// <summary>Holidays skipped in working-day counts and the burndown.</summary>
    public List<DateOnly> Holidays { get; set; } = [];
    /// <summary>Name for new sprints; {n} becomes the sprint number.</summary>
    public string SprintNamePattern { get; set; } = "Sprint {n}";
    /// <summary>Where unfinished tickets go when a sprint is completed.</summary>
    public CarryOverRule CarryOver { get; set; }
    /// <summary>Allowed story-point values.</summary>
    public PointScale PointScale { get; set; }
    /// <summary>FR-7.2: a blocked ticket escalates after this many working days (level 2 at twice that).</summary>
    public int EscalateAfterDays { get; set; } = 2;
    /// <summary>IANA time zone where the project's day starts (burndown days, dated Drive folders).</summary>
    public string TimeZone { get; set; } = DefaultTimeZone;

    /// <summary>Time zone when none is given: the owner's (week-4 DECISIONS).</summary>
    public const string DefaultTimeZone = "Asia/Kolkata";

    /// <summary>True when .NET knows the IANA id.</summary>
    /// <param name="id">Time zone id, e.g. "Europe/Berlin".</param>
    public static bool IsValidTimeZone(string? id) => id is { Length: > 0 and <= 64 } && TimeZoneInfo.TryFindSystemTimeZoneById(id, out _);

    /// <summary>The calendar date in an IANA time zone (UTC when the id is unknown).</summary>
    /// <param name="timeZone">Time zone id.</param>
    /// <param name="now">The instant; null = now.</param>
    public static DateOnly TodayIn(string timeZone, DateTimeOffset? now = null)
        => Platform.Dates.DateIn(now ?? DateTimeOffset.UtcNow, timeZone);

    /// <summary>Default length of a new sprint in days.</summary>
    public int SprintLengthDays => SprintCustomDays ?? SprintLengthWeeks * 7;
    /// <summary>Working days and holidays follow the org's calendar (FR-2.1); false once the Sprints tab overrides them.</summary>
    public bool InheritCalendar { get; set; } = true;
    /// <summary>Share of the working time that goes to tickets (FR-6.2): the rest is meetings, reviews and support.</summary>
    public decimal FocusFactor { get; set; } = 0.8m;
    /// <summary>A sprint can only start when each of its tickets has points (FR-3.8).</summary>
    public bool RequirePoints { get; set; }
    /// <summary>How tickets are estimated (points or hours).</summary>
    public Estimates Estimates { get; set; }
    /// <summary>Who can see it.</summary>
    public Visibility Visibility { get; set; }
    /// <summary>The sample project with demo data (FR-13.3): marked everywhere, left out of org-wide numbers, deleted in one click.</summary>
    public bool IsSample { get; init; }
    /// <summary>When it was archived; null while live.</summary>
    public DateTimeOffset? ArchivedAt { get; set; }
    /// <summary>Who created it.</summary>
    public Guid CreatedBy { get; init; }
    /// <summary>When it was created.</summary>
    public DateTimeOffset CreatedAt { get; init; } = DateTimeOffset.UtcNow;
}

/// <summary>A person in a project. UserId is null while their org invite is pending (bound on MemberJoined).</summary>
public sealed class ProjectMember : IOrgScoped
{
    /// <summary>Seat id.</summary>
    public Guid Id { get; init; } = Guid.CreateVersion7();
    /// <summary>Org (tenant) that owns this row.</summary>
    public Guid OrgId { get; set; }
    /// <summary>The project.</summary>
    public Guid ProjectId { get; init; }
    /// <summary>The person; null while their invite is pending.</summary>
    public Guid? UserId { get; set; }
    /// <summary>Their email (used to bind a pending seat).</summary>
    public required string Email { get; set; }
    /// <summary>Their name (the email while pending).</summary>
    public required string Name { get; set; }
    /// <summary>Project role.</summary>
    public ProjectRole Role { get; set; }
    /// <summary>When they were added.</summary>
    public DateTimeOffset AddedAt { get; set; } = DateTimeOffset.UtcNow;
    /// <summary>Deactivated in the org: keeps the seat (history shows the name) but can't be picked.</summary>
    public bool Deactivated { get; set; }

    /// <summary>Name as shown: "Ravi N. (deactivated)" once deactivated.</summary>
    public string ShownName => Deactivated ? $"{Name} (deactivated)" : Name;
}

/// <summary>One status of the org's own version of a project template (FR-3.5).</summary>
public sealed class OrgTemplateStatus : IOrgScoped
{
    /// <summary>Row id.</summary>
    public Guid Id { get; init; } = Guid.CreateVersion7();
    /// <summary>Org (tenant) that owns this row.</summary>
    public Guid OrgId { get; set; }
    /// <summary>The template it belongs to.</summary>
    public ProjectTemplate Template { get; init; }
    /// <summary>Status name.</summary>
    public required string Name { get; init; }
    /// <summary>To do, in progress or done.</summary>
    public StatusCategory Category { get; init; }
    /// <summary>Order.</summary>
    public int Position { get; init; }
}

public sealed class WorkflowStatus : IOrgScoped
{
    /// <summary>Status id.</summary>
    public Guid Id { get; init; } = Guid.CreateVersion7();
    /// <summary>Org (tenant) that owns this row.</summary>
    public Guid OrgId { get; set; }
    /// <summary>The project.</summary>
    public Guid ProjectId { get; init; }
    /// <summary>Status name, e.g. "In review".</summary>
    public required string Name { get; set; }
    /// <summary>To do, in progress or done.</summary>
    public StatusCategory Category { get; set; }
    /// <summary>Order on the board (left to right).</summary>
    public int Position { get; set; }
    /// <summary>Most tickets allowed in the column; null = no limit.</summary>
    public int? WipLimit { get; set; }

    /// <summary>Soft delete: old activity entries still resolve the name.</summary>
    public DateTimeOffset? DeletedAt { get; set; }

    /// <summary>Starting statuses for a template.</summary>
    /// <param name="template">The template picked on create.</param>
    public static IEnumerable<(string Name, StatusCategory Category)> For(ProjectTemplate template) => template switch
    {
        ProjectTemplate.Blank => [("To do", StatusCategory.ToDo), ("Done", StatusCategory.Done)],
        ProjectTemplate.Generic => [("To do", StatusCategory.ToDo), ("In progress", StatusCategory.InProgress), ("Done", StatusCategory.Done)],
        _ =>
        [
            ("To do", StatusCategory.ToDo), ("Reopened", StatusCategory.ToDo), ("In progress", StatusCategory.InProgress), ("In review", StatusCategory.InProgress),
            ("Ready for QA", StatusCategory.InProgress), ("In QA", StatusCategory.InProgress), ("Verified", StatusCategory.Done), ("Done", StatusCategory.Done),
        ],
    };
}

/// <summary>Every key a project has had: unique per org, so old ticket links (MA-142) keep working after a rename.</summary>
public sealed class ProjectKey : IOrgScoped
{
    /// <summary>Row id.</summary>
    public Guid Id { get; init; } = Guid.CreateVersion7();
    /// <summary>Org (tenant) that owns this row.</summary>
    public Guid OrgId { get; set; }
    /// <summary>The project.</summary>
    public Guid ProjectId { get; init; }
    /// <summary>A key the project has (or had).</summary>
    public required string Key { get; init; }
}

public sealed class ProjectStar : IOrgScoped
{
    /// <summary>Row id.</summary>
    public Guid Id { get; init; } = Guid.CreateVersion7();
    /// <summary>Org (tenant) that owns this row.</summary>
    public Guid OrgId { get; set; }
    /// <summary>The starred project.</summary>
    public Guid ProjectId { get; init; }
    /// <summary>Who starred it.</summary>
    public Guid UserId { get; init; }
}

/// <summary>Event: a project was created.</summary>
/// <param name="ProjectId">The project.</param>
/// <param name="OrgId">The org.</param>
/// <param name="Key">Project key, e.g. "MA".</param>
public sealed record ProjectCreated(Guid ProjectId, Guid OrgId, string Key);

/// <summary>Tickets in <paramref name="FromStatusId"/> move to <paramref name="ToStatusId"/>.</summary>
/// <param name="ProjectId">The project.</param>
/// <param name="FromStatusId">The deleted status.</param>
/// <param name="ToStatusId">Where its tickets go.</param>
public sealed record StatusDeleted(Guid ProjectId, Guid FromStatusId, Guid ToStatusId);

/// <summary>Event: a project was deleted for good (other modules delete its data).</summary>
/// <param name="ProjectId">The project.</param>
public sealed record ProjectDeleted(Guid ProjectId);
