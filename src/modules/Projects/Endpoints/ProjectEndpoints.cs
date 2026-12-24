using System.ComponentModel.DataAnnotations;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.EntityFrameworkCore;
using Npgsql;
using Orgs.Application;
using Platform;
using Projects.Application;
using Projects.Domain;
using Projects.Infrastructure;

namespace Projects.Endpoints;

/// <summary>A person to add to a project: a user id, or an email to invite.</summary>
/// <param name="UserId">An org member's user id.</param>
/// <param name="Email">Email to invite.</param>
/// <param name="Role">Project role.</param>
public sealed record PersonRequest(Guid? UserId, string? Email, ProjectRole Role);

/// <summary>Project settings form.</summary>
/// <param name="Name">Project name.</param>
/// <param name="Key">Project key.</param>
/// <param name="Description">Optional description.</param>
/// <param name="LeadUserId">Project lead.</param>
/// <param name="StartDate">Planned start.</param>
/// <param name="TargetEnd">Planned end.</param>
/// <param name="SprintLengthWeeks">Sprint length in weeks.</param>
/// <param name="Estimates">Points or hours.</param>
/// <param name="Visibility">Who can see the project.</param>
/// <param name="TimeZone">IANA time zone; null keeps the current one.</param>
/// <param name="EscalateAfterDays">Working days blocked before escalation (1 to 30); null keeps the current value.</param>
public sealed record ProjectDetails(
    string Name, string Key, string? Description, Guid? LeadUserId, DateOnly? StartDate, DateOnly? TargetEnd,
    int SprintLengthWeeks, Estimates Estimates, Visibility Visibility, string? TimeZone = null, int? EscalateAfterDays = null);

/// <summary>Create project form.</summary>
/// <param name="Template">Starting template.</param>
/// <param name="Name">Project name.</param>
/// <param name="Key">Project key.</param>
/// <param name="Description">Optional description.</param>
/// <param name="LeadUserId">Project lead.</param>
/// <param name="StartDate">Planned start.</param>
/// <param name="SprintLengthWeeks">Sprint length in weeks.</param>
/// <param name="Estimates">Points or hours.</param>
/// <param name="Visibility">Who can see the project.</param>
/// <param name="People">People to add.</param>
/// <param name="TimeZone">IANA time zone (the creator's browser); null or unknown = default.</param>
public sealed record CreateProjectRequest(
    ProjectTemplate Template, string Name, string Key, string? Description, Guid? LeadUserId, DateOnly? StartDate,
    int SprintLengthWeeks, Estimates Estimates, Visibility Visibility, PersonRequest[]? People, string? TimeZone = null);

/// <summary>One status in a workflow save.</summary>
/// <param name="Id">Existing status id; null for a new one.</param>
/// <param name="Name">Status name.</param>
/// <param name="Category">To do, in progress or done.</param>
/// <param name="WipLimit">Column limit; null = none.</param>
public sealed record StatusEdit(Guid? Id, string Name, StatusCategory Category, int? WipLimit);
/// <summary>A removed status and where its tickets go.</summary>
/// <param name="Id">The removed status.</param>
/// <param name="MoveToId">Status that takes its tickets.</param>
public sealed record StatusDeletion(Guid Id, Guid MoveToId);
/// <summary>Workflow save: the new list and any deletions.</summary>
/// <param name="Statuses">Statuses in the new order.</param>
/// <param name="Deletions">Removed statuses.</param>
public sealed record WorkflowRequest(StatusEdit[] Statuses, StatusDeletion[]? Deletions);
/// <summary>Archive confirmation.</summary>
/// <param name="ConfirmKey">The project key, typed to confirm.</param>
public sealed record ArchiveRequest(string ConfirmKey);
/// <summary>New project role for a seat.</summary>
/// <param name="Role">The new project role.</param>
public sealed record RoleRequest(ProjectRole Role);

/// <summary>Sprints tab (FR-3.7, FR-5.5).</summary>
/// <param name="SprintLengthWeeks">Default length in weeks (1 to 4), used when no custom length is set.</param>
/// <param name="SprintCustomDays">Custom length in days (3 to 42); null = weeks.</param>
/// <param name="SprintStartDay">Weekday new sprints start on.</param>
/// <param name="WorkingDays">Working weekdays.</param>
/// <param name="Holidays">Days off.</param>
/// <param name="SprintNamePattern">Name pattern; {n} is the number.</param>
/// <param name="CarryOver">Where unfinished tickets go on complete.</param>
public sealed record SprintSettingsRequest(
    int SprintLengthWeeks, int? SprintCustomDays, DayOfWeek SprintStartDay, DayOfWeek[]? WorkingDays, DateOnly[]? Holidays,
    string? SprintNamePattern, CarryOverRule CarryOver, bool InheritCalendar = false, decimal? FocusFactor = null);

/// <summary>Add everyone of a team to a project (FR-2.2).</summary>
/// <param name="TeamId">The team.</param>
/// <param name="Role">Role for people who aren't in the project yet.</param>
public sealed record AddTeamRequest(Guid TeamId, ProjectRole Role);

/// <summary>Estimation tab (FR-3.8).</summary>
/// <param name="Estimates">Points, hours or both.</param>
/// <param name="PointScale">Allowed point values.</param>
/// <param name="RequirePoints">A sprint can't start while a ticket in it has no points.</param>
public sealed record EstimationRequest(Estimates Estimates, PointScale PointScale, bool RequirePoints = false);

public static class ProjectEndpoints
{
    /// <summary>Maps /api/projects/* (list, create, settings, members, workflow, archive, delete).</summary>
    /// <param name="app">The route builder.</param>
    public static void MapProjectEndpoints(this IEndpointRouteBuilder app)
    {
        var all = app.MapGroup("/api/projects");
        all.MapGet("/", List);
        all.MapGet("/key-suggestion", async (string name, ProjectsDbContext db, CancellationToken ct) =>
            Results.Ok(new { key = await ProjectsService.SuggestKeyAsync(db, name, ct) }))
            .RequireOrgPermission(Permissions.ProjectCreate);
        all.MapPost("/", Create).RequireOrgPermission(Permissions.ProjectCreate);

        var one = app.MapGroup("/api/projects/{projectId:guid}");
        one.MapGet("/", Get).RequireProjectPermission(Permissions.ProjectView);
        one.MapPut("/", Update).RequireProjectPermission(Permissions.ProjectSettingsEdit);
        one.MapPost("/star", (Guid projectId, ProjectsDbContext db, ICurrentUser me, CancellationToken ct) => Star(projectId, true, db, me, ct))
            .RequireProjectPermission(Permissions.ProjectView);
        one.MapDelete("/star", (Guid projectId, ProjectsDbContext db, ICurrentUser me, CancellationToken ct) => Star(projectId, false, db, me, ct))
            .RequireProjectPermission(Permissions.ProjectView);

        one.MapGet("/members", ListMembers).RequireProjectPermission(Permissions.ProjectView);
        one.MapPost("/members", AddMember).RequireProjectPermission(Permissions.ProjectMembersManage);
        one.MapPost("/members/team", AddTeam).RequireProjectPermission(Permissions.ProjectMembersManage);
        one.MapPatch("/members/{memberId:guid}", ChangeRole).RequireProjectPermission(Permissions.ProjectMembersManage);
        one.MapDelete("/members/{memberId:guid}", RemoveMember).RequireProjectPermission(Permissions.ProjectMembersManage);
        one.MapPost("/members/{memberId:guid}/resend", async (Guid projectId, Guid memberId, ProjectsDbContext db, IOrgsApi orgs, CancellationToken ct) =>
        {
            var m = await db.Members.FirstOrDefaultAsync(x => x.Id == memberId && x.ProjectId == projectId && x.UserId == null, ct);
            return m is not null && await orgs.ResendInviteAsync(m.Email, ct) ? Results.NoContent() : PermissionFilters.NotFound();
        }).RequireProjectPermission(Permissions.ProjectMembersManage);

        one.MapPut("/workflow", SaveWorkflow).RequireProjectPermission(Permissions.ProjectSettingsEdit);
        one.MapPut("/sprint-settings", SaveSprintSettings).RequireProjectPermission(Permissions.ProjectSettingsEdit);
        one.MapPut("/estimation", async (Guid projectId, EstimationRequest req, ProjectsDbContext db, CancellationToken ct) =>
        {
            if (!Enum.IsDefined(req.Estimates) || !Enum.IsDefined(req.PointScale))
            {
                return Invalid("estimates", "Pick an estimate mode and a point scale.");
            }

            // Ticket points are never rewritten: values off the new scale are flagged where they show.
            await db.Projects.Where(p => p.Id == projectId).ExecuteUpdateAsync(
                u => u.SetProperty(p => p.Estimates, req.Estimates).SetProperty(p => p.PointScale, req.PointScale).SetProperty(p => p.RequirePoints, req.RequirePoints), ct);
            return Results.NoContent();
        }).RequireProjectPermission(Permissions.ProjectSettingsEdit);
        one.MapPost("/archive", Archive).RequireProjectPermission(Permissions.ProjectArchive);
        one.MapPost("/restore", async (Guid projectId, ProjectsDbContext db, CancellationToken ct) =>
        {
            await db.Projects.Where(p => p.Id == projectId).ExecuteUpdateAsync(s => s.SetProperty(p => p.ArchivedAt, (DateTimeOffset?)null), ct);
            return Results.NoContent();
        }).RequireProjectPermission(Permissions.ProjectArchive);
        one.MapDelete("/", DeleteForGood).RequireProjectPermission(Permissions.ProjectView);
        one.MapDelete("/sample", async (Guid projectId, ProjectsDbContext db, IOrgsApi orgs, IAuditLog audit, CancellationToken ct) =>
        {
            // One click, no archive and no waiting: this is demo data. A real project never gets here.
            if (await db.Projects.FirstOrDefaultAsync(x => x.Id == projectId && x.IsSample, ct) is not { } p)
            {
                return Results.Problem(statusCode: 409, title: "Only the sample project can be deleted this way.");
            }

            await RemoveAsync(p, db, audit, ct);
            await orgs.RecordActivationAsync(Activation.SampleDeleted, ct);
            return Results.NoContent();
        }).RequireProjectPermission(Permissions.ProjectArchive);
    }

    /// <summary>GET /api/projects: projects the user can see, with counts and stars.</summary>
    /// <param name="archived">True for archived projects, false or missing for live ones.</param>
    /// <param name="db">The module database.</param>
    /// <param name="me">The signed-in user.</param>
    /// <param name="ct">Cancels the request.</param>
    private static async Task<IResult> List(bool? archived, ProjectsDbContext db, ICurrentUser me, CancellationToken ct)
    {
        if (!me.IsAuthenticated || await me.GetOrgRoleAsync(ct) is not { } role)
        {
            return Results.Problem(statusCode: 401, title: "Sign in first.");
        }

        var userId = me.UserId;
        var showArchived = archived == true;
        var myRoles = await db.Members.Where(m => m.UserId == userId).ToDictionaryAsync(m => m.ProjectId, m => m.Role, ct);
        var projects = await db.Projects.Where(p => showArchived ? p.ArchivedAt != null : p.ArchivedAt == null)
            .OrderBy(p => p.Name).ToListAsync(ct);
        var ids = projects.Select(p => p.Id).ToList();
        var counts = await db.Members.Where(m => ids.Contains(m.ProjectId)).GroupBy(m => m.ProjectId)
            .Select(g => new { g.Key, Count = g.Count() }).ToDictionaryAsync(x => x.Key, x => x.Count, ct);
        var names = await db.Members.Where(m => ids.Contains(m.ProjectId) && m.UserId != null)
            .Select(m => new { m.UserId, Name = m.Deactivated ? m.Name + " (deactivated)" : m.Name }).Distinct().ToListAsync(ct);
        var stars = (await db.Stars.Where(s => s.UserId == userId).Select(s => s.ProjectId).ToListAsync(ct)).ToHashSet();

        var rows = projects
            .Select(p => (p, perms: Permissions.ForProject(role, myRoles.TryGetValue(p.Id, out var r) ? r : null, p.Visibility == Visibility.Org, p.ArchivedAt is not null)))
            .Where(x => x.perms.Count > 0)
            .Select(x => new
            {
                x.p.Id,
                x.p.Key,
                x.p.Name,
                x.p.LeadUserId,
                LeadName = names.FirstOrDefault(n => n.UserId == x.p.LeadUserId)?.Name,
                Members = counts.GetValueOrDefault(x.p.Id),
                Starred = stars.Contains(x.p.Id),
                x.p.ArchivedAt,
                Permissions = x.perms,
                x.p.IsSample,
            })
            .OrderByDescending(x => x.Starred);
        return Results.Ok(rows);
    }

    /// <summary>POST /api/projects: creates a project with its template statuses and first members.</summary>
    /// <param name="req">Name, key, template, visibility, members.</param>
    /// <param name="db">The module database.</param>
    /// <param name="orgs">Orgs module API.</param>
    /// <param name="me">The signed-in user.</param>
    /// <param name="ct">Cancels the request.</param>
    private static async Task<IResult> Create(CreateProjectRequest req, ProjectsDbContext db, IOrgsApi orgs, ICurrentUser me, CancellationToken ct)
    {
        var key = req.Key?.Trim().ToUpperInvariant() ?? "";
        if (Validate(req.Name, key, req.Description, req.SprintLengthWeeks) is { } invalid)
        {
            return invalid;
        }

        if (await db.Keys.AnyAsync(k => k.Key == key, ct))
        {
            return KeyTaken(key);
        }

        var creator = await orgs.GetMemberAsync(me.UserId, ct);
        if (creator is null || (req.LeadUserId is { } lead && await orgs.GetMemberAsync(lead, ct) is null))
        {
            return Results.ValidationProblem(new Dictionary<string, string[]> { ["leadUserId"] = ["Pick a lead from your organization."] });
        }

        var calendar = await orgs.GetCalendarAsync(ct);
        var project = new Project
        {
            Key = key,
            Name = req.Name.Trim(),
            Description = Blank(req.Description),
            Template = req.Template,
            LeadUserId = req.LeadUserId ?? me.UserId,
            StartDate = req.StartDate,
            SprintLengthWeeks = req.SprintLengthWeeks,
            Estimates = req.Estimates,
            Visibility = req.Visibility,
            TimeZone = Project.IsValidTimeZone(req.TimeZone) ? req.TimeZone! : calendar.TimeZone,
            WorkingDays = [.. calendar.WorkingDays],
            Holidays = [.. calendar.Holidays],
            CreatedBy = me.UserId,
        };
        db.Projects.Add(project);
        db.Keys.Add(new ProjectKey { ProjectId = project.Id, Key = key });
        var position = 0;
        var own = await db.TemplateStatuses.Where(x => x.Template == req.Template).OrderBy(x => x.Position).ToListAsync(ct);
        foreach (var (name, category) in own.Count > 0 ? own.Select(x => (x.Name, x.Category)) : WorkflowStatus.For(req.Template))
        {
            db.Statuses.Add(new WorkflowStatus { ProjectId = project.Id, Name = name, Category = category, Position = position++ });
        }

        // The creator (and the lead) are Project Managers.
        var people = new List<PersonRequest> { new(me.UserId, null, ProjectRole.ProjectManager) };
        if (project.LeadUserId != me.UserId)
        {
            people.Add(new(project.LeadUserId, null, ProjectRole.ProjectManager));
        }

        foreach (var person in people.Concat(req.People ?? []))
        {
            var outcome = await AddPersonAsync(db, orgs, me, project.Id, person, ct);
            if (outcome is not null)
            {
                return outcome;
            }
        }

        db.Outbox.Add(new ProjectCreated(project.Id, project.OrgId, key));
        try
        {
            await db.SaveChangesAsync(ct);
        }
        catch (DbUpdateException ex) when (ex.InnerException is PostgresException { SqlState: PostgresErrorCodes.UniqueViolation })
        {
            return KeyTaken(key);
        }

        await orgs.RecordActivationAsync(Activation.FirstProjectCreated, ct);
        return Results.Created($"/api/projects/{project.Id}", new { project.Id, project.Key });
    }

    /// <summary>GET /api/projects/{projectId}: details, statuses and the user's permissions.</summary>
    /// <param name="projectId">The project.</param>
    /// <param name="http">The current HTTP request.</param>
    /// <param name="db">The module database.</param>
    /// <param name="me">The signed-in user.</param>
    /// <param name="ct">Cancels the request.</param>
    private static async Task<IResult> Get(Guid projectId, HttpContext http, ProjectsDbContext db, ICurrentUser me, CancellationToken ct)
    {
        var p = await db.Projects.FirstAsync(x => x.Id == projectId, ct);
        var access = http.ProjectAccess();
        var userId = me.UserId;
        return Results.Ok(new
        {
            p.Id,
            p.Key,
            p.Name,
            p.Description,
            p.Template,
            p.LeadUserId,
            p.StartDate,
            p.TargetEnd,
            p.SprintLengthWeeks,
            p.SprintCustomDays,
            p.SprintLengthDays,
            p.SprintStartDay,
            WorkingDays = p.WorkingDays.Select(d => (DayOfWeek)d),
            p.Holidays,
            p.InheritCalendar,
            p.FocusFactor,
            p.RequirePoints,
            p.SprintNamePattern,
            p.CarryOver,
            p.Estimates,
            p.PointScale,
            PointValues = PointScales.Values(p.PointScale),
            p.Visibility,
            p.TimeZone,
            p.EscalateAfterDays,
            p.ArchivedAt,
            CanDeleteAt = p.ArchivedAt?.Add(Project.DeleteAfter),
            Starred = await db.Stars.AnyAsync(s => s.ProjectId == projectId && s.UserId == userId, ct),
            Statuses = await db.Statuses.Where(s => s.ProjectId == projectId && s.DeletedAt == null).OrderBy(s => s.Position)
                .Select(s => new { s.Id, s.Name, s.Category, s.Position, s.WipLimit }).ToListAsync(ct),
            MyRole = access.Role,
            access.OrgRole,
            Permissions = access.Permissions,
            p.IsSample,
        });
    }

    /// <summary>PUT /api/projects/{projectId}: saves name, key, description and settings (old key kept as an alias).</summary>
    /// <param name="projectId">The project.</param>
    /// <param name="req">The new details.</param>
    /// <param name="db">The module database.</param>
    /// <param name="orgs">Orgs module API.</param>
    /// <param name="ct">Cancels the request.</param>
    private static async Task<IResult> Update(Guid projectId, ProjectDetails req, ProjectsDbContext db, IOrgsApi orgs, CancellationToken ct)
    {
        var key = req.Key?.Trim().ToUpperInvariant() ?? "";
        if (Validate(req.Name, key, req.Description, req.SprintLengthWeeks) is { } invalid)
        {
            return invalid;
        }

        if (req.StartDate is { } s && req.TargetEnd is { } e && e < s)
        {
            return Results.ValidationProblem(new Dictionary<string, string[]> { ["targetEnd"] = ["Target end must be after the start date."] });
        }

        if (req.TimeZone is not null && !Project.IsValidTimeZone(req.TimeZone))
        {
            return Results.ValidationProblem(new Dictionary<string, string[]> { ["timeZone"] = ["Pick a time zone from the list."] });
        }

        if (req.EscalateAfterDays is < 1 or > 30)
        {
            return Results.ValidationProblem(new Dictionary<string, string[]> { ["escalateAfterDays"] = ["Pick 1 to 30 working days."] });
        }

        if (req.LeadUserId is { } lead && await orgs.GetMemberAsync(lead, ct) is null)
        {
            return Results.ValidationProblem(new Dictionary<string, string[]> { ["leadUserId"] = ["Pick a lead from your organization."] });
        }

        var p = await db.Projects.FirstAsync(x => x.Id == projectId, ct);
        if (key != p.Key)
        {
            var owner = await db.Keys.Where(k => k.Key == key).Select(k => (Guid?)k.ProjectId).FirstOrDefaultAsync(ct);
            if (owner is { } other && other != projectId)
            {
                return KeyTaken(key);
            }

            if (owner is null)
            {
                db.Keys.Add(new ProjectKey { ProjectId = projectId, Key = key });
            }

            p.Key = key;
        }

        p.Name = req.Name.Trim();
        p.Description = Blank(req.Description);
        p.LeadUserId = req.LeadUserId;
        p.StartDate = req.StartDate;
        p.TargetEnd = req.TargetEnd;
        p.SprintLengthWeeks = req.SprintLengthWeeks;
        p.Estimates = req.Estimates;
        p.Visibility = req.Visibility;
        p.TimeZone = req.TimeZone ?? p.TimeZone;
        p.EscalateAfterDays = req.EscalateAfterDays ?? p.EscalateAfterDays;
        try
        {
            await db.SaveChangesAsync(ct);
        }
        catch (DbUpdateException ex) when (ex.InnerException is PostgresException { SqlState: PostgresErrorCodes.UniqueViolation })
        {
            return KeyTaken(key);
        }

        return Results.NoContent();
    }

    /// <summary>POST/DELETE /api/projects/{projectId}/star: stars or unstars for the current user.</summary>
    /// <param name="projectId">The project.</param>
    /// <param name="on">True to star, false to unstar.</param>
    /// <param name="db">The module database.</param>
    /// <param name="me">The signed-in user.</param>
    /// <param name="ct">Cancels the request.</param>
    private static async Task<IResult> Star(Guid projectId, bool on, ProjectsDbContext db, ICurrentUser me, CancellationToken ct)
    {
        var userId = me.UserId;
        var existing = await db.Stars.FirstOrDefaultAsync(s => s.ProjectId == projectId && s.UserId == userId, ct);
        if (on && existing is null)
        {
            db.Stars.Add(new ProjectStar { ProjectId = projectId, UserId = userId });
        }
        else if (!on && existing is not null)
        {
            db.Stars.Remove(existing);
        }

        await db.SaveChangesAsync(ct);
        return Results.NoContent();
    }

    /// <summary>GET …/members: the project's seats, joined and pending.</summary>
    /// <param name="projectId">The project.</param>
    /// <param name="db">The module database.</param>
    /// <param name="ct">Cancels the request.</param>
    private static async Task<IResult> ListMembers(Guid projectId, ProjectsDbContext db, CancellationToken ct) =>
        Results.Ok(await db.Members.Where(m => m.ProjectId == projectId).OrderBy(m => m.UserId == null).ThenBy(m => m.Name)
            .Select(m => new { m.Id, m.UserId, Name = m.Deactivated ? m.Name + " (deactivated)" : m.Name, m.Email, m.Role, Pending = m.UserId == null, m.AddedAt, m.Deactivated }).ToListAsync(ct));

    /// <summary>POST …/members: adds an org member or invites an email.</summary>
    /// <param name="projectId">The project.</param>
    /// <param name="req">User id or email, and the project role.</param>
    /// <param name="db">The module database.</param>
    /// <param name="orgs">Orgs module API.</param>
    /// <param name="me">The signed-in user.</param>
    /// <param name="ct">Cancels the request.</param>
    private static async Task<IResult> AddMember(Guid projectId, PersonRequest req, ProjectsDbContext db, IOrgsApi orgs, ICurrentUser me, CancellationToken ct)
    {
        if (await AddPersonAsync(db, orgs, me, projectId, req, ct) is { } problem)
        {
            return problem;
        }

        await db.SaveChangesAsync(ct);
        return Results.NoContent();
    }

    /// <summary>POST …/members/team: adds everyone of a team who isn't in the project yet, in one step.</summary>
    /// <param name="projectId">The project.</param>
    /// <param name="req">Team and role.</param>
    /// <param name="db">The module database.</param>
    /// <param name="orgs">Orgs module API.</param>
    /// <param name="me">The signed-in user.</param>
    /// <param name="audit">Audit log.</param>
    /// <param name="ct">Cancels the request.</param>
    private static async Task<IResult> AddTeam(Guid projectId, AddTeamRequest req, ProjectsDbContext db, IOrgsApi orgs, ICurrentUser me, IAuditLog audit, CancellationToken ct)
    {
        if (!Enum.IsDefined(req.Role) || await orgs.GetTeamAsync(req.TeamId, ct) is not { } team)
        {
            return Invalid("teamId", "Pick a team of your organization.");
        }

        foreach (var userId in team)
        {
            if (await AddPersonAsync(db, orgs, me, projectId, new PersonRequest(userId, null, req.Role), ct) is { } problem)
            {
                return problem;
            }
        }

        var added = db.ChangeTracker.Entries<ProjectMember>().Count(e => e.State == EntityState.Added);
        await db.SaveChangesAsync(ct);
        if (added > 0)
        {
            await audit.WriteAsync(AuditActions.ProjectRoleChanged, (await db.Projects.Where(p => p.Id == projectId).Select(p => p.Name).FirstAsync(ct)), $"Added a team: {added} people as {req.Role}", ct: ct);
        }

        return Results.Ok(new { Added = added });
    }

    /// <summary>PATCH …/members/{memberId}: changes a seat's role (a project keeps at least one manager).</summary>
    /// <param name="projectId">The project.</param>
    /// <param name="memberId">The project seat (member row) id.</param>
    /// <param name="req">The new role.</param>
    /// <param name="db">The module database.</param>
    /// <param name="ct">Cancels the request.</param>
    private static async Task<IResult> ChangeRole(Guid projectId, Guid memberId, RoleRequest req, HttpContext http, ProjectsDbContext db, IAuditLog audit, CancellationToken ct)
    {
        var m = await db.Members.FirstOrDefaultAsync(x => x.Id == memberId && x.ProjectId == projectId, ct);
        if (m is null)
        {
            return PermissionFilters.NotFound();
        }

        if (m.Role == ProjectRole.ProjectManager && req.Role != ProjectRole.ProjectManager && await IsLastManagerAsync(db, projectId, ct))
        {
            return LastManager();
        }

        var before = m.Role;
        m.Role = req.Role;
        await db.SaveChangesAsync(ct);
        await audit.WriteAsync(AuditActions.ProjectRoleChanged, m.UserId is null ? m.Email : null, $"{before} to {req.Role} in {http.ProjectAccess().Name}", m.UserId, ct);
        return Results.NoContent();
    }

    /// <summary>DELETE …/members/{memberId}: removes a seat (not the last manager).</summary>
    /// <param name="projectId">The project.</param>
    /// <param name="memberId">The project seat (member row) id.</param>
    /// <param name="db">The module database.</param>
    /// <param name="ct">Cancels the request.</param>
    private static async Task<IResult> RemoveMember(Guid projectId, Guid memberId, HttpContext http, ProjectsDbContext db, IAuditLog audit, CancellationToken ct)
    {
        var m = await db.Members.FirstOrDefaultAsync(x => x.Id == memberId && x.ProjectId == projectId, ct);
        if (m is null)
        {
            return PermissionFilters.NotFound();
        }

        if (m.Role == ProjectRole.ProjectManager && await IsLastManagerAsync(db, projectId, ct))
        {
            return LastManager();
        }

        db.Members.Remove(m);
        await db.SaveChangesAsync(ct);
        await audit.WriteAsync(AuditActions.ProjectRoleChanged, m.UserId is null ? m.Email : null, $"Removed from {http.ProjectAccess().Name} (was {m.Role})", m.UserId, ct);
        return Results.NoContent();
    }

    /// <summary>The list is the new order. Live statuses left out must be in deletions, naming where their tickets go.</summary>
    /// <param name="projectId">The project.</param>
    /// <param name="req">Ordered statuses and where deleted statuses' tickets move.</param>
    /// <param name="db">The module database.</param>
    /// <param name="ct">Cancels the request.</param>
    private static async Task<IResult> SaveWorkflow(Guid projectId, WorkflowRequest req, ProjectsDbContext db, CancellationToken ct)
    {
        var current = await db.Statuses.Where(s => s.ProjectId == projectId && s.DeletedAt == null).ToListAsync(ct);
        var keptIds = req.Statuses.Where(s => s.Id is not null).Select(s => s.Id!.Value).ToHashSet();
        var deletions = (req.Deletions ?? []).ToDictionary(d => d.Id, d => d.MoveToId);
        var names = req.Statuses.Select(s => s.Name?.Trim() ?? "").ToList();

        string? error =
            req.Statuses.Length == 0 ? "Keep at least one status." :
            names.Any(n => n.Length is 0 or > 40) ? "Each status needs a name (up to 40 characters)." :
            names.Distinct(StringComparer.OrdinalIgnoreCase).Count() != names.Count ? "Status names must be different." :
            req.Statuses.Any(s => s.WipLimit is < 1 or > 999) ? "WIP limit must be between 1 and 999, or empty." :
            keptIds.Any(id => current.All(c => c.Id != id)) ? "A status in the list no longer exists. Reload and try again." :
            current.Any(c => !keptIds.Contains(c.Id) && !(deletions.TryGetValue(c.Id, out var to) && keptIds.Contains(to)))
                ? "Choose where to move the tickets of each deleted status." : null;
        if (error is not null)
        {
            return Results.ValidationProblem(new Dictionary<string, string[]> { ["statuses"] = [error] });
        }

        var now = DateTimeOffset.UtcNow;
        foreach (var gone in current.Where(c => !keptIds.Contains(c.Id)))
        {
            gone.DeletedAt = now;
            gone.Position = -1;
            db.Outbox.Add(new StatusDeleted(projectId, gone.Id, deletions[gone.Id]));
        }

        for (var i = 0; i < req.Statuses.Length; i++)
        {
            var edit = req.Statuses[i];
            var status = edit.Id is { } id ? current.First(c => c.Id == id) : db.Statuses.Add(new WorkflowStatus { ProjectId = projectId, Name = "" }).Entity;
            status.Name = names[i];
            status.Category = edit.Category;
            status.WipLimit = edit.WipLimit;
            status.Position = i;
        }

        await db.SaveChangesAsync(ct);
        return Results.NoContent();
    }

    /// <summary>PUT …/sprint-settings: default length, start day, working days, holidays, name pattern, carry-over rule.</summary>
    /// <param name="projectId">The project.</param>
    /// <param name="req">The Sprints tab form.</param>
    /// <param name="db">The module database.</param>
    /// <param name="ct">Cancels the request.</param>
    private static async Task<IResult> SaveSprintSettings(Guid projectId, SprintSettingsRequest req, ProjectsDbContext db, IOrgsApi orgs, CancellationToken ct)
    {
        var pattern = req.SprintNamePattern?.Trim() ?? "";
        var days = (req.WorkingDays ?? []).Where(Enum.IsDefined).Distinct().Order().ToList();
        string? error =
            req.SprintCustomDays is { } custom && !SprintCalendar.IsValidLength(custom) ? "A custom sprint is 3 to 42 days." :
            req.SprintLengthWeeks is < 1 or > 4 ? "Sprint length is 1 to 4 weeks." :
            !Enum.IsDefined(req.SprintStartDay) ? "Pick the day sprints start on." :
            !req.InheritCalendar && days.Count == 0 ? "Pick at least one working day." :
            req.FocusFactor is < 0.1m or > 1 ? "The focus factor is 10% to 100%." :
            req.Holidays?.Length > 100 ? "Keep the holiday list under 100 days." :
            pattern.Length is 0 or > 40 || !pattern.Contains("{n}", StringComparison.Ordinal) ? "The name pattern needs {n} for the number (up to 40 characters)." :
            !Enum.IsDefined(req.CarryOver) ? "Pick what happens to unfinished tickets." : null;
        if (error is not null)
        {
            return Invalid("sprints", error);
        }

        var p = await db.Projects.FirstAsync(x => x.Id == projectId, ct);
        p.SprintLengthWeeks = req.SprintLengthWeeks;
        p.SprintCustomDays = req.SprintCustomDays;
        p.SprintStartDay = req.SprintStartDay;
        p.InheritCalendar = req.InheritCalendar;
        p.FocusFactor = req.FocusFactor ?? p.FocusFactor;
        var calendar = req.InheritCalendar ? await orgs.GetCalendarAsync(ct) : null;
        p.WorkingDays = calendar?.WorkingDays.ToList() ?? days.Select(d => (int)d).ToList();
        p.Holidays = calendar?.Holidays.ToList() ?? (req.Holidays ?? []).Distinct().Order().ToList();
        p.SprintNamePattern = pattern;
        p.CarryOver = req.CarryOver;
        await db.SaveChangesAsync(ct);
        return Results.NoContent();
    }

    /// <summary>POST …/archive: makes the project read-only (project key typed to confirm).</summary>
    /// <param name="projectId">The project.</param>
    /// <param name="req">The project key, typed to confirm.</param>
    /// <param name="db">The module database.</param>
    /// <param name="ct">Cancels the request.</param>
    private static async Task<IResult> Archive(Guid projectId, ArchiveRequest req, ProjectsDbContext db, CancellationToken ct)
    {
        var p = await db.Projects.FirstAsync(x => x.Id == projectId, ct);
        if (!string.Equals(req.ConfirmKey?.Trim(), p.Key, StringComparison.OrdinalIgnoreCase))
        {
            return Results.ValidationProblem(new Dictionary<string, string[]> { ["confirmKey"] = [$"Type the key {p.Key} to confirm."] });
        }

        p.ArchivedAt ??= DateTimeOffset.UtcNow;
        await db.SaveChangesAsync(ct);
        return Results.NoContent();
    }

    /// <summary>DELETE /api/projects/{projectId}: deletes a project for good, 30 days after it was archived (Owner only).</summary>
    /// <param name="projectId">The project.</param>
    /// <param name="http">The current HTTP request.</param>
    /// <param name="db">The module database.</param>
    /// <param name="ct">Cancels the request.</param>
    private static async Task<IResult> DeleteForGood(Guid projectId, HttpContext http, ProjectsDbContext db, IAuditLog audit, CancellationToken ct)
    {
        if (!Permissions.OrgHas(http.ProjectAccess().OrgRole, Permissions.ProjectDeleteForGood))
        {
            return PermissionFilters.Forbidden();
        }

        var p = await db.Projects.FirstAsync(x => x.Id == projectId, ct);
        if (p.ArchivedAt is not { } archivedAt || archivedAt.Add(Project.DeleteAfter) > DateTimeOffset.UtcNow)
        {
            return Results.Problem(statusCode: 409, title: "A project can be deleted for good 30 days after it was archived.");
        }

        await RemoveAsync(p, db, audit, ct);
        return Results.NoContent();
    }

    /// <summary>Deletes a project's own rows; every other module deletes its part when it gets ProjectDeleted.</summary>
    private static async Task RemoveAsync(Project p, ProjectsDbContext db, IAuditLog audit, CancellationToken ct)
    {
        var projectId = p.Id;
        await using var tx = await db.Database.BeginTransactionAsync(ct);
        await db.Members.Where(x => x.ProjectId == projectId).ExecuteDeleteAsync(ct);
        await db.Statuses.Where(x => x.ProjectId == projectId).ExecuteDeleteAsync(ct);
        await db.Stars.Where(x => x.ProjectId == projectId).ExecuteDeleteAsync(ct);
        await db.Keys.Where(x => x.ProjectId == projectId).ExecuteDeleteAsync(ct);
        await db.CustomFields.Where(x => x.ProjectId == projectId).ExecuteDeleteAsync(ct);
        db.Projects.Remove(p);
        db.Outbox.Add(new ProjectDeleted(projectId));
        await db.SaveChangesAsync(ct);
        await tx.CommitAsync(ct);
        await audit.WriteAsync(AuditActions.ProjectDeleted, $"{p.Key} · {p.Name}", ct: ct);
    }

    /// <summary>Adds an org member by id, or by email: an existing org member directly, anyone else via an org invite (seat stays pending).</summary>
    /// <param name="db">The module database.</param>
    /// <param name="orgs">Orgs module API.</param>
    /// <param name="me">The signed-in user.</param>
    /// <param name="projectId">The project.</param>
    /// <param name="req">User id or email, and the project role.</param>
    /// <param name="ct">Cancels the request.</param>
    private static async Task<IResult?> AddPersonAsync(ProjectsDbContext db, IOrgsApi orgs, ICurrentUser me, Guid projectId, PersonRequest req, CancellationToken ct)
    {
        MemberInfo? member;
        string email;
        if (req.UserId is { } userId)
        {
            member = await orgs.GetMemberAsync(userId, ct);
            if (member is null)
            {
                return Results.ValidationProblem(new Dictionary<string, string[]> { ["people"] = ["That person is not in your organization."] });
            }

            email = member.Email;
        }
        else if (!string.IsNullOrWhiteSpace(req.Email) && new EmailAddressAttribute().IsValid(req.Email))
        {
            email = req.Email.Trim().ToLowerInvariant();
            member = (await orgs.GetMembersAsync(ct)).FirstOrDefault(m => m.Email == email);
        }
        else
        {
            return Results.ValidationProblem(new Dictionary<string, string[]> { ["people"] = ["Enter a valid email address."] });
        }

        var tracked = db.Members.Local.FirstOrDefault(m => m.ProjectId == projectId && m.Email == email)
            ?? await db.Members.FirstOrDefaultAsync(m => m.ProjectId == projectId && m.Email == email, ct);
        if (tracked is not null)
        {
            return null; // already in the project: keep their role
        }

        if (member is null)
        {
            // A Viewer from outside joins the org as a Guest (sees only invited projects); anyone else as a Member.
            var orgRole = req.Role == ProjectRole.Viewer ? OrgRole.Guest : OrgRole.Member;
            var invited = await orgs.InviteAsync(email, orgRole, me.Name, ct);
            if (invited == InviteOutcome.LimitReached)
            {
                return Results.Problem(statusCode: 409, type: "plan-limit", title: "The Free plan allows up to 10 users. Upgrade to add more people.");
            }

            if (invited == InviteOutcome.AlreadyMember)
            {
                return Invalid("people", "This person is deactivated. An admin can reactivate them first.");
            }
        }

        db.Members.Add(new ProjectMember { ProjectId = projectId, UserId = member?.UserId, Email = email, Name = member?.Name ?? email, Role = req.Role });
        return null;
    }

    /// <summary>Checks the project form fields; null when all are fine.</summary>
    /// <param name="name">Project name.</param>
    /// <param name="key">Project key.</param>
    /// <param name="description">Optional description.</param>
    /// <param name="sprintWeeks">Sprint length in weeks.</param>
    private static IResult? Validate(string? name, string key, string? description, int sprintWeeks) =>
        string.IsNullOrWhiteSpace(name) || name.Trim().Length > 120 ? Invalid("name", "Name the project (up to 120 characters).")
        : !ProjectsService.IsValidKey(key) ? Invalid("key", "Key: 2 to 10 letters or digits, starting with a letter.")
        : description?.Length > 2000 ? Invalid("description", "Keep the description under 2000 characters.")
        : sprintWeeks is < 1 or > 4 ? Invalid("sprintLengthWeeks", "Sprint length is 1 to 4 weeks.")
        : null;

    /// <summary>Validation problem for one field.</summary>
    /// <param name="field">Form field name.</param>
    /// <param name="message">Text shown under the field.</param>
    private static IResult Invalid(string field, string message) =>
        Results.ValidationProblem(new Dictionary<string, string[]> { [field] = [message] });

    /// <summary>409 problem: the key is used (now or before) in this org.</summary>
    /// <param name="key">The taken key.</param>
    private static IResult KeyTaken(string key) =>
        Results.Problem(statusCode: 409, type: "key-taken", title: $"The key {key} is already used in your organization. Pick another.");

    /// <summary>409 problem: the project needs at least one manager.</summary>
    private static IResult LastManager() =>
        Results.Problem(statusCode: 409, title: "A project needs at least one Project Manager.");

    /// <summary>True when only one joined Project manager is left.</summary>
    /// <param name="db">The module database.</param>
    /// <param name="projectId">The project.</param>
    /// <param name="ct">Cancels the request.</param>
    private static async Task<bool> IsLastManagerAsync(ProjectsDbContext db, Guid projectId, CancellationToken ct) =>
        await db.Members.CountAsync(m => m.ProjectId == projectId && m.Role == ProjectRole.ProjectManager && !m.Deactivated, ct) <= 1;

    /// <summary>Trimmed text, or null when empty.</summary>
    /// <param name="s">Text from the form.</param>
    private static string? Blank(string? s) => string.IsNullOrWhiteSpace(s) ? null : s.Trim();
}
