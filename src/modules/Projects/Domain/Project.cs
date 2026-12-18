using Platform;

namespace Projects.Domain;

public enum ProjectTemplate
{
    Scrum,
    Kanban,
    BugTracking,
    Generic,
    Blank,
}

public enum Estimates
{
    PointsAndHours,
    PointsOnly,
    HoursOnly,
}

public enum Visibility
{
    /// <summary>Everyone in the org can view; only members edit.</summary>
    Org,

    /// <summary>Private: members only.</summary>
    Members,
}

public enum StatusCategory
{
    ToDo,
    InProgress,
    Done,
}

public sealed class Project : IOrgScoped
{
    public static readonly TimeSpan DeleteAfter = TimeSpan.FromDays(30);

    public Guid Id { get; init; } = Guid.CreateVersion7();
    public Guid OrgId { get; set; }
    public required string Key { get; set; }
    public required string Name { get; set; }
    public string? Description { get; set; }
    public ProjectTemplate Template { get; init; }
    public Guid? LeadUserId { get; set; }
    public DateOnly? StartDate { get; set; }
    public DateOnly? TargetEnd { get; set; }
    public int SprintLengthWeeks { get; set; } = 2;
    public Estimates Estimates { get; set; }
    public Visibility Visibility { get; set; }
    public DateTimeOffset? ArchivedAt { get; set; }
    public Guid CreatedBy { get; init; }
    public DateTimeOffset CreatedAt { get; init; } = DateTimeOffset.UtcNow;
}

/// <summary>A person in a project. UserId is null while their org invite is pending (bound on MemberJoined).</summary>
public sealed class ProjectMember : IOrgScoped
{
    public Guid Id { get; init; } = Guid.CreateVersion7();
    public Guid OrgId { get; set; }
    public Guid ProjectId { get; init; }
    public Guid? UserId { get; set; }
    public required string Email { get; set; }
    public required string Name { get; set; }
    public ProjectRole Role { get; set; }
    public DateTimeOffset AddedAt { get; set; } = DateTimeOffset.UtcNow;
}

public sealed class WorkflowStatus : IOrgScoped
{
    public Guid Id { get; init; } = Guid.CreateVersion7();
    public Guid OrgId { get; set; }
    public Guid ProjectId { get; init; }
    public required string Name { get; set; }
    public StatusCategory Category { get; set; }
    public int Position { get; set; }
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
            ("To do", StatusCategory.ToDo), ("In progress", StatusCategory.InProgress), ("In review", StatusCategory.InProgress),
            ("Ready for QA", StatusCategory.InProgress), ("Done", StatusCategory.Done),
        ],
    };
}

/// <summary>Every key a project has had: unique per org, so old ticket links (MA-142) keep working after a rename.</summary>
public sealed class ProjectKey : IOrgScoped
{
    public Guid Id { get; init; } = Guid.CreateVersion7();
    public Guid OrgId { get; set; }
    public Guid ProjectId { get; init; }
    public required string Key { get; init; }
}

public sealed class ProjectStar : IOrgScoped
{
    public Guid Id { get; init; } = Guid.CreateVersion7();
    public Guid OrgId { get; set; }
    public Guid ProjectId { get; init; }
    public Guid UserId { get; init; }
}

public sealed record ProjectCreated(Guid ProjectId, Guid OrgId, string Key);

/// <summary>Tickets in <paramref name="FromStatusId"/> move to <paramref name="ToStatusId"/>.</summary>
public sealed record StatusDeleted(Guid ProjectId, Guid FromStatusId, Guid ToStatusId);

public sealed record ProjectDeleted(Guid ProjectId);
