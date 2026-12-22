using System.Globalization;
using System.Text.Json;
using System.Text.Json.Nodes;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using Platform;
using Projects.Application;
using Tickets.Application;
using Tickets.Domain;
using Tickets.Infrastructure;
using JsonOptions = Microsoft.AspNetCore.Http.Json.JsonOptions;

namespace Tickets.Endpoints;

/// <summary>New ticket form.</summary>
/// <param name="Type">Ticket type.</param>
/// <param name="Title">Ticket title.</param>
/// <param name="Description">Optional description.</param>
/// <param name="StatusId">Starting status; null = first.</param>
/// <param name="AssigneeUserId">Assignee.</param>
/// <param name="Priority">Priority; null = Medium.</param>
/// <param name="Points">Story points.</param>
/// <param name="Hours">Estimated hours.</param>
/// <param name="Labels">Labels.</param>
/// <param name="DueDate">Due date.</param>
/// <param name="ParentId">Parent: the story/task/bug of a sub-task, or the epic of a story/task/bug.</param>
/// <param name="Steps">Bug: steps to reproduce.</param>
/// <param name="Expected">Bug: what should happen.</param>
/// <param name="Actual">Bug: what happens instead.</param>
/// <param name="Environment">Bug: where it happens.</param>
/// <param name="Severity">Bug: how bad it is.</param>
/// <param name="Fields">Custom field values (field id → value).</param>
/// <param name="MilestoneId">Milestone or release of this project.</param>
public sealed record CreateTicketRequest(
    TicketType Type, string Title, string? Description, Guid? StatusId, Guid? AssigneeUserId, Priority? Priority,
    decimal? Points, decimal? Hours, string[]? Labels, DateOnly? DueDate, Guid? ParentId,
    string? Steps, string? Expected, string? Actual, string? Environment, Severity? Severity, JsonObject? Fields = null, Guid? MilestoneId = null);

public static class TicketEndpoints
{
    /// <summary>Maps ticket create/list under a project, and /api/tickets/* (by key, update, activity, QA, open counts).</summary>
    /// <param name="app">The route builder.</param>
    public static void MapTicketEndpoints(this IEndpointRouteBuilder app)
    {
        var inProject = app.MapGroup("/api/projects/{projectId:guid}/tickets");
        inProject.MapPost("/", Create).RequireProjectPermission(Permissions.TicketCreate);
        inProject.MapGet("/", List).RequireProjectPermission(Permissions.ProjectView);

        var tickets = app.MapGroup("/api/tickets");
        tickets.MapGet("/open-counts", OpenCounts);
        tickets.MapGet("/{key}", GetByKey);
        tickets.MapPatch("/{id:guid}", Update);
        tickets.MapGet("/{id:guid}/activity", Activity);
        tickets.MapPost("/{id:guid}/qa", Qa);
    }

    /// <summary>POST /api/projects/{projectId}/tickets: creates a ticket with the next KEY-n number.</summary>
    /// <param name="projectId">The project.</param>
    /// <param name="req">Title, type, status, assignee and other fields.</param>
    /// <param name="http">The current HTTP request.</param>
    /// <param name="db">The module database.</param>
    /// <param name="projects">Projects module API.</param>
    /// <param name="me">The signed-in user.</param>
    /// <param name="ct">Cancels the request.</param>
    internal static async Task<IResult> Create(
        Guid projectId, CreateTicketRequest req, HttpContext http, TicketsDbContext db, IProjectsApi projects, ICurrentUser me, WorkloadQueries workload, CancellationToken ct)
    {
        var access = http.ProjectAccess();
        var statuses = await projects.GetStatusesAsync(projectId, ct);
        var people = await projects.GetPeopleAsync(projectId, ct);
        var errors = new Dictionary<string, string[]>();
        var title = req.Title?.Trim() ?? "";
        if (title.Length is 0 or > 200)
        {
            errors["title"] = ["Give the ticket a short title (up to 200 characters)."];
        }

        var statusId = req.StatusId ?? statuses.FirstOrDefault()?.Id;
        if (statusId is null || statuses.All(s => s.Id != statusId))
        {
            errors["statusId"] = ["Pick a status of this project."];
        }

        if (req.AssigneeUserId is { } assignee && CheckAssignee(access, me, people, assignee) is { } assigneeError)
        {
            return assigneeError;
        }

        var parent = req.ParentId is { } pid ? await db.Tickets.FirstOrDefaultAsync(t => t.Id == pid && t.ProjectId == projectId, ct) : null;
        if (req.ParentId is not null && parent is null)
        {
            errors["parentId"] = ["Pick a parent ticket in this project."];
        }
        else if (TicketHierarchy.Error(req.Type, parent?.Type) is { } hierarchyError)
        {
            errors["parentId"] = [hierarchyError];
        }

        var parentId = parent?.Id;
        if (req.MilestoneId is { } mid && !await db.Milestones.AnyAsync(m => m.Id == mid && m.ProjectId == projectId, ct))
        {
            errors["milestoneId"] = ["Pick a milestone of this project."];
        }

        if (ValidateNumbers(req.Points, req.Hours) is { } numberError)
        {
            errors["points"] = [numberError];
        }

        var custom = CustomValues.Apply(await projects.GetCustomFieldsAsync(projectId, ct), req.Type, req.Fields, null, people.Select(p => p.UserId).ToList(), creating: true);
        if (custom.Error is { } customError)
        {
            errors["fields"] = [customError];
        }

        if (errors.Count > 0)
        {
            return Results.ValidationProblem(errors);
        }

        // Number and ticket in one transaction: a failed insert gives the number back.
        await using var tx = await db.Database.BeginTransactionAsync(ct);
        var number = await db.NextNumberAsync(projectId, ct);
        var ticket = new Ticket
        {
            ProjectId = projectId,
            Number = number,
            Rank = number,
            Type = req.Type,
            ParentId = parentId,
            Title = title,
            Description = Blank(req.Description),
            StatusId = statusId!.Value,
            AssigneeUserId = req.AssigneeUserId,
            Priority = req.Priority ?? Priority.Medium,
            Points = req.Points,
            Hours = req.Hours,
            Labels = CleanLabels(req.Labels),
            DueDate = req.DueDate,
            Steps = req.Type == TicketType.Bug ? Blank(req.Steps) : null,
            Expected = req.Type == TicketType.Bug ? Blank(req.Expected) : null,
            Actual = req.Type == TicketType.Bug ? Blank(req.Actual) : null,
            Environment = req.Type == TicketType.Bug ? Blank(req.Environment) : null,
            Severity = req.Type == TicketType.Bug ? req.Severity : null,
            Fields = custom.Json,
            MilestoneId = req.MilestoneId,
            ReporterUserId = me.UserId,
        };
        db.Tickets.Add(ticket);
        // Auto-watch (FR-4.6): the reporter and the assignee.
        foreach (var watcher in new[] { me.UserId, req.AssigneeUserId ?? me.UserId }.Distinct())
        {
            await db.WatchAsync(ticket.Id, watcher, ct);
        }

        if (ticket.AssigneeUserId is { } taker && ticket.DueDate is not null
            && await workload.WarningAsync(projectId, Subject(ticket), taker, ct) is { } over)
        {
            db.Outbox.Add(new TicketChanged(ticket.Id, me.Name, ticket.CreatedAt, [new FieldChange("Over capacity", null, over)], me.UserId));
        }

        db.Outbox.Add(new TicketCreated(ticket.Id, projectId, me.Name, ticket.CreatedAt, me.UserId));
        if (ticket.AssigneeUserId is { } assigned && assigned != me.UserId)
        {
            db.Outbox.Add(new TicketAssigned(ticket.Id, $"{access.Key}-{ticket.Number}", title, assigned, me.UserId, me.Name, ticket.CreatedAt));
        }
        await db.SaveChangesAsync(ct);
        await tx.CommitAsync(ct);
        return Results.Created($"/api/tickets/{access.Key}-{ticket.Number}", new { ticket.Id, Key = $"{access.Key}-{ticket.Number}" });
    }

    /// <summary>GET /api/projects/{projectId}/tickets: newest 500 tickets, optionally the children of one.</summary>
    /// <param name="projectId">The project.</param>
    /// <param name="parentId">Only children of this ticket; null for all.</param>
    /// <param name="http">The current HTTP request.</param>
    /// <param name="db">The module database.</param>
    /// <param name="ct">Cancels the request.</param>
    private static async Task<IResult> List(Guid projectId, Guid? parentId, HttpContext http, TicketsDbContext db, CancellationToken ct)
    {
        var key = http.ProjectAccess().Key;
        var query = db.Tickets.Where(t => t.ProjectId == projectId);
        query = parentId is { } p ? query.Where(t => t.ParentId == p) : query;
        var rows = await query.OrderByDescending(t => t.Number).Take(500)
            .Select(t => new { t.Id, t.Number, t.Type, t.Title, t.StatusId, t.SprintId, t.MilestoneId, t.Rank, t.AssigneeUserId, t.Priority, t.Points, t.Hours, t.Labels, t.DueDate, t.StartDate, t.ParentId, t.BlockedReason, t.BlockedAt, t.BlockedByTicketId, t.EscalationLevel, t.Fields })
            .ToListAsync(ct);
        // Checklist progress for board cards (FR-4.4).
        var ids = rows.Select(t => t.Id).ToList();
        var checklists = await db.Checklist.Where(c => ids.Contains(c.TicketId)).GroupBy(c => c.TicketId)
            .Select(g => new { g.Key, Done = g.Count(c => c.Done), Total = g.Count() }).ToDictionaryAsync(g => g.Key, ct);
        return Results.Ok(rows.Select(t => new
        {
            t.Id, Key = $"{key}-{t.Number}", t.Type, t.Title, t.StatusId, t.SprintId, t.MilestoneId, t.Rank, t.AssigneeUserId, t.Priority, t.Points, t.Hours, t.Labels, t.DueDate, t.StartDate, t.ParentId,
            t.BlockedReason, t.BlockedAt, t.BlockedByTicketId, t.EscalationLevel, Fields = CustomValues.Read(t.Fields),
            Checklist = checklists.TryGetValue(t.Id, out var c) ? new { c.Done, c.Total } : null,
        }));
    }

    /// <summary>GET /api/tickets/{key}: one ticket by KEY-n, with names and the caller's permissions.</summary>
    /// <param name="key">Ticket key, e.g. "MA-142".</param>
    /// <param name="db">The module database.</param>
    /// <param name="access">Checks the user's access to a project.</param>
    /// <param name="projects">Projects module API.</param>
    /// <param name="me">The signed-in user.</param>
    /// <param name="ct">Cancels the request.</param>
    private static async Task<IResult> GetByKey(string key, TicketsDbContext db, IProjectAccess access, IProjectsApi projects, ICurrentUser me, CancellationToken ct)
    {
        if (!me.IsAuthenticated)
        {
            return Results.Problem(statusCode: 401, title: "Sign in first.");
        }

        if (await FindByKeyAsync(key, db, access, projects, ct) is not var (t, project))
        {
            return PermissionFilters.NotFound();
        }

        var projectId = project.ProjectId;
        var blocker = t.BlockedByTicketId is { } bid ? await db.Tickets.AsNoTracking().FirstOrDefaultAsync(x => x.Id == bid, ct) : null;
        var blockerProject = blocker is null ? null : await access.GetAsync(blocker.ProjectId, ct);

        var parent = t.ParentId is { } pid ? await db.Tickets.Where(x => x.Id == pid).Select(x => new { x.Id, x.Number, x.Title, x.Type }).FirstOrDefaultAsync(ct) : null;
        var subTasks = await db.Tickets.Where(x => x.ParentId == t.Id).OrderBy(x => x.Number)
            .Select(x => new { x.Id, x.Number, x.Title, x.Type, x.StatusId, x.AssigneeUserId, x.Points }).ToListAsync(ct);
        var statuses = await projects.GetStatusesAsync(projectId, ct);
        var done = statuses.Where(s => s.Category == Projects.Domain.StatusCategory.Done).Select(s => s.Id).ToHashSet();
        var milestone = t.MilestoneId is { } msid ? await db.Milestones.Where(m => m.Id == msid).Select(m => new { m.Id, m.Name, m.Type }).FirstOrDefaultAsync(ct) : null;
        var watchers = await db.Watchers.Where(w => w.TicketId == t.Id).Select(w => new { w.UserId, w.Reviewer }).ToListAsync(ct);
        var people = await projects.GetPeopleAsync(projectId, ct);
        return Results.Ok(new
        {
            t.Id,
            Key = $"{project.Key}-{t.Number}",
            t.ProjectId,
            ProjectKey = project.Key,
            ProjectName = project.Name,
            project.IsArchived,
            t.Type,
            t.Title,
            t.Description,
            t.StatusId,
            t.AssigneeUserId,
            t.Priority,
            t.Points,
            t.Hours,
            t.Labels,
            t.DueDate,
            t.StartDate,
            t.Steps,
            t.Expected,
            t.Actual,
            t.Environment,
            t.Severity,
            Fields = CustomValues.Read(t.Fields),
            CustomFields = (await projects.GetCustomFieldsAsync(projectId, ct)).Where(f => Projects.Domain.CustomFieldRules.Applies(f.AppliesTo, t.Type.ToString())),
            t.BlockedReason,
            t.BlockedAt,
            t.EscalationLevel,
            BlockedBy = blocker is null || blockerProject is null ? null : new { blocker.Id, Key = $"{blockerProject.Key}-{blocker.Number}", blocker.Title },
            t.ReporterUserId,
            t.CreatedAt,
            t.UpdatedAt,
            Parent = parent is null ? null : new { parent.Id, Key = $"{project.Key}-{parent.Number}", parent.Title, parent.Type },
            SubTasks = subTasks.Select(s => new { s.Id, Key = $"{project.Key}-{s.Number}", s.Title, s.Type, s.StatusId, s.AssigneeUserId }),
            // Children done / total and points (Epic progress, FR-4.1).
            Progress = new
            {
                Done = subTasks.Count(s => done.Contains(s.StatusId)),
                Total = subTasks.Count,
                DonePoints = subTasks.Where(s => done.Contains(s.StatusId)).Sum(s => s.Points ?? 0),
                TotalPoints = subTasks.Sum(s => s.Points ?? 0),
            },
            t.MilestoneId,
            Milestone = milestone,
            Milestones = await db.Milestones.Where(m => m.ProjectId == projectId).OrderBy(m => m.TargetDate == null).ThenBy(m => m.TargetDate)
                .Select(m => new { m.Id, m.Name, m.Type }).ToListAsync(ct),
            Links = await TicketWorkEndpoints.LinksAsync(t.Id, db, access, ct),
            Checklist = await db.Checklist.Where(c => c.TicketId == t.Id).OrderBy(c => c.Rank).Select(c => new { c.Id, c.Text, c.Done, c.Rank }).ToListAsync(ct),
            Watching = watchers.Any(w => w.UserId == me.UserId),
            Watchers = watchers.Select(w => new { w.UserId, Name = NameOf(people, w.UserId), w.Reviewer }),
            Statuses = statuses,
            People = people,
            project.Permissions,
        });
    }

    /// <summary>Fields present in the body change. Status needs transition rights, assignee needs assign rights; the rest needs edit rights.</summary>
    /// <param name="id">The ticket.</param>
    /// <param name="body">Raw JSON body (a missing field differs from null).</param>
    /// <param name="db">The module database.</param>
    /// <param name="accessor">Checks the user's access to a project.</param>
    /// <param name="projects">Projects module API.</param>
    /// <param name="me">The signed-in user.</param>
    /// <param name="json">App JSON settings for reading the body.</param>
    /// <param name="workload">Capacity check for a new assignee.</param>
    /// <param name="ct">Cancels the request.</param>
    internal static async Task<IResult> Update(
        Guid id, JsonObject body, TicketsDbContext db, IProjectAccess accessor, IProjectsApi projects, ICurrentUser me, IOptions<JsonOptions> json, WorkloadQueries workload, CancellationToken ct)
    {
        if (!me.IsAuthenticated)
        {
            return Results.Problem(statusCode: 401, title: "Sign in first.");
        }

        var t = await db.Tickets.FirstOrDefaultAsync(x => x.Id == id, ct);
        var access = t is null ? null : await accessor.GetAsync(t.ProjectId, ct);
        if (t is null || access is null)
        {
            return PermissionFilters.NotFound();
        }

        if (!access.Can(Permissions.TicketEdit))
        {
            return access.IsArchived ? PermissionFilters.Archived() : PermissionFilters.Forbidden();
        }

        var opts = json.Value.SerializerOptions;
        // Read<T>(name): the body field "name" as T, or default when absent.
        T? Read<T>(string name) => body[name] is { } node ? node.Deserialize<T>(opts) : default;
        var changes = new List<FieldChange>();
        // Track(field, from, to): records a field change for the activity log when the shown value differs.
        void Track(string field, object? from, object? to)
        {
            var (f, s) = (Show(from), Show(to));
            if (f != s)
            {
                changes.Add(new FieldChange(field, f, s));
            }
        }

        var statuses = await projects.GetStatusesAsync(t.ProjectId, ct);
        var people = await projects.GetPeopleAsync(t.ProjectId, ct);
        Guid? newTaker = null;
        var saveQuietly = false; // changes that save without an activity entry (board order, blocked-by link)
        try
        {
            if (body.ContainsKey("title"))
            {
                var title = Read<string>("title")?.Trim() ?? "";
                if (title.Length is 0 or > 200)
                {
                    return Invalid("title", "Give the ticket a short title (up to 200 characters).");
                }

                Track("Title", t.Title, title);
                t.Title = title;
            }

            if (body.ContainsKey("statusId"))
            {
                var statusId = Read<Guid>("statusId");
                var to = statuses.FirstOrDefault(s => s.Id == statusId);
                if (to is null)
                {
                    return Invalid("statusId", "Pick a status of this project.");
                }

                var own = t.AssigneeUserId == me.UserId && access.Can(Permissions.TicketTransitionOwn);
                if (statusId != t.StatusId && !access.Can(Permissions.TicketTransitionAny) && !own)
                {
                    return Results.Problem(statusCode: 403, title: "You can move only tickets assigned to you.");
                }

                Track("Status", statuses.FirstOrDefault(s => s.Id == t.StatusId)?.Name, to.Name);
                t.StatusId = statusId;
            }

            // FR-14.4: a Reopened ticket goes back to In progress when someone picks it up (gets assigned), unless this request moves it itself.
            if (!body.ContainsKey("statusId") && Read<Guid?>("assigneeUserId") is { } picker && picker != t.AssigneeUserId
                && statuses.FirstOrDefault(s => s.Id == t.StatusId) is { } reopened && QaStates.IsReopened(reopened.Name) && QaStates.BackToWork(statuses) is { } work)
            {
                Track("Status", reopened.Name, work.Name);
                t.StatusId = work.Id;
            }

            // Board order. Reordering is a move, so it needs the same rights as a status change (not logged in activity).
            if (body.ContainsKey("rank"))
            {
                var rank = Read<double>("rank");
                if (!double.IsFinite(rank))
                {
                    return Invalid("rank", "Rank must be a number.");
                }

                if (rank != t.Rank && !access.Can(Permissions.TicketTransitionAny) && !(t.AssigneeUserId == me.UserId && access.Can(Permissions.TicketTransitionOwn)))
                {
                    return Results.Problem(statusCode: 403, title: "You can move only tickets assigned to you.");
                }

                saveQuietly |= rank != t.Rank;
                t.Rank = rank;
            }

            // Sprint planning: move into a planned or active sprint, or back to the backlog (null).
            if (body.ContainsKey("sprintId"))
            {
                var sprintId = Read<Guid?>("sprintId");
                if (sprintId != t.SprintId)
                {
                    if (!access.Can(Permissions.SprintManage))
                    {
                        return Results.Problem(statusCode: 403, title: "Only Team Leads and Project Managers plan sprints.");
                    }

                    var sprints = await db.Sprints.Where(x => x.ProjectId == t.ProjectId && (x.Id == sprintId || x.Id == t.SprintId))
                        .Select(x => new { x.Id, x.Name, x.Status }).ToListAsync(ct);
                    var to = sprints.FirstOrDefault(x => x.Id == sprintId);
                    if (sprintId is not null && (to is null || to.Status == SprintStatus.Completed))
                    {
                        return Invalid("sprintId", "Pick a planned or active sprint of this project.");
                    }

                    Track("Sprint", sprints.FirstOrDefault(x => x.Id == t.SprintId)?.Name ?? "Backlog", to?.Name ?? "Backlog");
                    t.SprintId = sprintId;
                }
            }

            if (body.ContainsKey("assigneeUserId"))
            {
                var assignee = Read<Guid?>("assigneeUserId");
                if (assignee != t.AssigneeUserId)
                {
                    // Unassigning yourself is fine with assign.self; anything else is checked like a new assignee.
                    var selfUnassign = assignee is null && t.AssigneeUserId == me.UserId && access.Can(Permissions.TicketAssignSelf);
                    if (!selfUnassign && (assignee is { } a ? CheckAssignee(access, me, people, a) : access.Can(Permissions.TicketAssignAny) ? null : Forbidden()) is { } error)
                    {
                        return error;
                    }

                    Track("Assignee", NameOf(people, t.AssigneeUserId), NameOf(people, assignee));
                    t.AssigneeUserId = assignee;
                    newTaker = assignee;
                    if (assignee is { } watcher)
                    {
                        await db.WatchAsync(t.Id, watcher, ct);
                    }

                    if (assignee is { } newAssignee && newAssignee != me.UserId)
                    {
                        db.Outbox.Add(new TicketAssigned(t.Id, $"{access.Key}-{t.Number}", t.Title, newAssignee, me.UserId, me.Name, DateTimeOffset.UtcNow));
                    }
                }
            }

            // Blocked flag: a reason blocks (optionally "blocked by" another ticket's key); null unblocks.
            if (body.ContainsKey("blockedReason"))
            {
                var reason = Blank(Read<string>("blockedReason"));
                if (reason?.Length > 500)
                {
                    return Invalid("blockedReason", "Keep the reason under 500 characters.");
                }

                Guid? blockedBy = null;
                if (reason is not null && Blank(Read<string>("blockedByKey")) is { } byKey)
                {
                    var found = await FindByKeyAsync(byKey.ToUpperInvariant(), db, accessor, projects, ct);
                    if (found is not var (blocker, _) || blocker.Id == t.Id)
                    {
                        return Invalid("blockedByKey", $"There is no other ticket {byKey} that you can see.");
                    }

                    blockedBy = blocker.Id;
                }

                Track("Blocked", t.BlockedReason, reason);
                if ((reason is null) != (t.BlockedReason is null))
                {
                    t.EscalationLevel = 0; // unblocking clears the escalation; re-blocking starts a new clock
                }

                if (reason is not null && t.BlockedReason is null)
                {
                    t.BlockedAt = DateTimeOffset.UtcNow;
                    db.Outbox.Add(new TicketBlocked(t.Id, $"{access.Key}-{t.Number}", t.Title, t.AssigneeUserId, me.UserId, me.Name, reason, t.BlockedAt.Value));
                }

                saveQuietly |= blockedBy != t.BlockedByTicketId; // a new "blocked by" alone still saves
                (t.BlockedReason, t.BlockedByTicketId) = (reason, blockedBy);
                t.BlockedAt = reason is null ? null : t.BlockedAt;
            }

            if (body.ContainsKey("milestoneId"))
            {
                var milestoneId = Read<Guid?>("milestoneId");
                if (milestoneId != t.MilestoneId)
                {
                    var names = await db.Milestones.Where(m => m.ProjectId == t.ProjectId && (m.Id == milestoneId || m.Id == t.MilestoneId))
                        .Select(m => new { m.Id, m.Name }).ToListAsync(ct);
                    if (milestoneId is not null && names.All(m => m.Id != milestoneId))
                    {
                        return Invalid("milestoneId", "Pick a milestone of this project.");
                    }

                    Track("Milestone", names.FirstOrDefault(m => m.Id == t.MilestoneId)?.Name, names.FirstOrDefault(m => m.Id == milestoneId)?.Name);
                    t.MilestoneId = milestoneId;
                }
            }

            // Hierarchy (FR-4.1): put a story/task/bug under an epic (or take it out), or a sub-task under another parent.
            if (body.ContainsKey("parentId"))
            {
                var parentId = Read<Guid?>("parentId");
                if (parentId != t.ParentId)
                {
                    var parent = parentId is { } pid ? await db.Tickets.AsNoTracking().FirstOrDefaultAsync(x => x.Id == pid && x.ProjectId == t.ProjectId && x.Id != t.Id, ct) : null;
                    if (parentId is not null && parent is null)
                    {
                        return Invalid("parentId", "Pick a parent ticket in this project.");
                    }

                    if (TicketHierarchy.Error(t.Type, parent?.Type) is { } hierarchyError)
                    {
                        return Invalid("parentId", hierarchyError);
                    }

                    var oldParent = t.ParentId is { } op ? await db.Tickets.Where(x => x.Id == op).Select(x => (int?)x.Number).FirstOrDefaultAsync(ct) : null;
                    Track("Parent", oldParent is { } on ? $"{access.Key}-{on}" : null, parent is null ? null : $"{access.Key}-{parent.Number}");
                    t.ParentId = parentId;
                }
            }

            if (body.ContainsKey("description"))
            {
                var description = Blank(Read<string>("description"));
                if (description?.Length > 20000)
                {
                    return Invalid("description", "The description is too long.");
                }

                if (description != t.Description)
                {
                    changes.Add(new FieldChange("Description", null, "edited"));
                }

                t.Description = description;
            }

            if (body.ContainsKey("priority"))
            {
                var priority = Read<Priority>("priority");
                Track("Priority", t.Priority, priority);
                t.Priority = priority;
            }

            if (body.ContainsKey("points") || body.ContainsKey("hours"))
            {
                var points = body.ContainsKey("points") ? Read<decimal?>("points") : t.Points;
                var hours = body.ContainsKey("hours") ? Read<decimal?>("hours") : t.Hours;
                if (ValidateNumbers(points, hours) is { } numberError)
                {
                    return Invalid("points", numberError);
                }

                Track("Points", t.Points, points);
                Track("Hours", t.Hours, hours);
                (t.Points, t.Hours) = (points, hours);
            }

            if (body.ContainsKey("labels"))
            {
                var labels = CleanLabels(Read<string[]>("labels"));
                Track("Labels", string.Join(", ", t.Labels), string.Join(", ", labels));
                t.Labels = labels;
            }

            if (body.ContainsKey("dueDate"))
            {
                var due = Read<DateOnly?>("dueDate");
                Track("Due date", t.DueDate, due);
                t.DueDate = due;
            }

            if (body.ContainsKey("startDate"))
            {
                var start = Read<DateOnly?>("startDate");
                Track("Start date", t.StartDate, start);
                t.StartDate = start;
            }

            if (t.StartDate > t.DueDate)
            {
                return Invalid("startDate", "The start date must be on or before the due date.");
            }

            if (t.Type == TicketType.Bug)
            {
                foreach (var (name, label, max) in new[] { ("steps", "Steps", 4000), ("expected", "Expected", 2000), ("actual", "Actual", 2000), ("environment", "Environment", 500) })
                {
                    if (body.ContainsKey(name))
                    {
                        var value = Blank(Read<string>(name));
                        if (value?.Length > max)
                        {
                            return Invalid(name, $"{label} is too long.");
                        }

                        var prop = typeof(Ticket).GetProperty(label)!;
                        if ((string?)prop.GetValue(t) != value)
                        {
                            changes.Add(new FieldChange(label, null, "edited"));
                        }

                        prop.SetValue(t, value);
                    }
                }

                if (body.ContainsKey("severity"))
                {
                    var severity = Read<Severity?>("severity");
                    Track("Severity", t.Severity, severity);
                    t.Severity = severity;
                }
            }

            if (body.ContainsKey("fields"))
            {
                var custom = CustomValues.Apply(await projects.GetCustomFieldsAsync(t.ProjectId, ct), t.Type, body["fields"] as JsonObject, t.Fields,
                    people.Select(p => p.UserId).ToList(), creating: false);
                if (custom.Error is { } customError)
                {
                    return Invalid("fields", customError);
                }

                changes.AddRange(custom.Changes);
                t.Fields = custom.Json;
            }
        }
        catch (JsonException)
        {
            return Results.Problem(statusCode: 400, title: "Some values are not in the right format.");
        }

        // FR-6.4: over capacity is only a warning; the picker shows it, and taking the ticket anyway is logged here.
        if (newTaker is { } person && await workload.WarningAsync(t.ProjectId, Subject(t), person, ct) is { } over)
        {
            changes.Add(new FieldChange("Over capacity", null, over));
        }

        if (changes.Count > 0)
        {
            t.UpdatedAt = DateTimeOffset.UtcNow;
            db.Outbox.Add(new TicketChanged(t.Id, me.Name, t.UpdatedAt, changes, me.UserId));
            if (changes.LastOrDefault(c => c.Field == "Status") is { } moved)
            {
                await StatusChangedAsync(t, access.Key, changes.First(c => c.Field == "Status").From ?? "", moved.To ?? "", db, me, ct);
            }
        }

        if (changes.Count > 0 || saveQuietly)
        {
            await db.SaveChangesAsync(ct);
        }

        return Results.NoContent();
    }

    /// <summary>Queues FR-10.2 "status changed on a watched ticket" for watchers and the assignee (not the actor); one per person.</summary>
    /// <param name="t">The ticket.</param>
    /// <param name="projectKey">Its project key.</param>
    /// <param name="from">Old status name.</param>
    /// <param name="to">New status name.</param>
    /// <param name="db">The module database.</param>
    /// <param name="me">The signed-in user.</param>
    /// <param name="ct">Cancels the request.</param>
    internal static async Task StatusChangedAsync(Ticket t, string projectKey, string from, string to, TicketsDbContext db, ICurrentUser me, CancellationToken ct)
    {
        var id = t.Id;
        var people = await db.Watchers.Where(w => w.TicketId == id).Select(w => w.UserId).ToListAsync(ct);
        var recipients = people.Append(t.AssigneeUserId ?? Guid.Empty).Where(u => u != Guid.Empty && u != me.UserId).Distinct().ToList();
        if (recipients.Count > 0)
        {
            db.Outbox.Add(new TicketStatusChanged(t.Id, $"{projectKey}-{t.Number}", t.Title, from, to, recipients, me.Name, DateTimeOffset.UtcNow));
        }
    }

    /// <summary>GET /api/tickets/{id}/activity: the newest 200 history entries.</summary>
    /// <param name="id">The ticket.</param>
    /// <param name="db">The module database.</param>
    /// <param name="access">Checks the user's access to a project.</param>
    /// <param name="ct">Cancels the request.</param>
    private static async Task<IResult> Activity(Guid id, TicketsDbContext db, IProjectAccess access, CancellationToken ct)
    {
        var projectId = await db.Tickets.Where(t => t.Id == id).Select(t => (Guid?)t.ProjectId).FirstOrDefaultAsync(ct);
        if (projectId is null || await access.GetAsync(projectId.Value, ct) is null)
        {
            return PermissionFilters.NotFound();
        }

        return Results.Ok(await db.Activity.Where(a => a.TicketId == id).OrderByDescending(a => a.At).Take(200)
            .Select(a => new { a.Id, a.ActorName, a.Kind, a.Changes, a.At }).ToListAsync(ct));
    }

    /// <summary>Open (not Done) tickets per project, for the projects the caller can see.</summary>
    /// <param name="projectIds">Comma-separated project ids.</param>
    /// <param name="db">The module database.</param>
    /// <param name="access">Checks the user's access to a project.</param>
    /// <param name="projects">Projects module API.</param>
    /// <param name="ct">Cancels the request.</param>
    private static async Task<IResult> OpenCounts(string? projectIds, TicketsDbContext db, IProjectAccess access, IProjectsApi projects, CancellationToken ct)
    {
        var result = new Dictionary<Guid, int>();
        foreach (var raw in (projectIds ?? "").Split(',', StringSplitOptions.RemoveEmptyEntries).Take(200))
        {
            if (Guid.TryParse(raw, out var projectId) && await access.GetAsync(projectId, ct) is not null)
            {
                var done = (await projects.GetStatusesAsync(projectId, ct)).Where(s => s.Category == Projects.Domain.StatusCategory.Done).Select(s => s.Id).ToList();
                result[projectId] = await db.Tickets.CountAsync(t => t.ProjectId == projectId && !done.Contains(t.StatusId), ct);
            }
        }

        return Results.Ok(result);
    }

    /// <summary>KEY-n → the ticket and the caller's access to its project; null when either isn't visible.</summary>
    /// <param name="key">Ticket key, e.g. "MA-142".</param>
    /// <param name="db">The module database.</param>
    /// <param name="access">Checks the user's access to a project.</param>
    /// <param name="projects">Projects module API.</param>
    /// <param name="ct">Cancels the request.</param>
    internal static async Task<(Ticket Ticket, ProjectAccess Access)?> FindByKeyAsync(string key, TicketsDbContext db, IProjectAccess access, IProjectsApi projects, CancellationToken ct)
    {
        var dash = key.LastIndexOf('-');
        if (dash <= 0 || !int.TryParse(key[(dash + 1)..], NumberStyles.None, CultureInfo.InvariantCulture, out var number)
            || await projects.FindByKeyAsync(key[..dash], ct) is not { } projectId)
        {
            return null;
        }

        var t = await db.Tickets.AsNoTracking().FirstOrDefaultAsync(x => x.ProjectId == projectId && x.Number == number, ct);
        if (t is null && await db.KeyAliases.Where(a => a.ProjectId == projectId && a.Number == number).Select(a => (Guid?)a.TicketId).FirstOrDefaultAsync(ct) is { } movedId)
        {
            // An old key of a moved ticket: answer with the ticket where it is now (the SPA swaps the URL to the new key).
            t = await db.Tickets.AsNoTracking().FirstOrDefaultAsync(x => x.Id == movedId, ct);
        }

        return t is not null && await access.GetAsync(t.ProjectId, ct) is { } project ? (t, project) : null;
    }

    /// <summary>QA result.</summary>
    /// <param name="Result">"Pass" or "Fail".</param>
    /// <param name="Note">Why it failed.</param>
    public sealed record QaRequest(string? Result, string? Note);

    /// <summary>FR-7 / FR-14.4 QA states: a ticket in Ready for QA or In QA passes (→ Verified, else first Done status) or fails (→ Reopened, else In progress; note required).</summary>
    /// <param name="id">The ticket.</param>
    /// <param name="req">Result ("pass" or "fail") and the fail note.</param>
    /// <param name="db">The module database.</param>
    /// <param name="accessor">Checks the user's access to a project.</param>
    /// <param name="projects">Projects module API.</param>
    /// <param name="me">The signed-in user.</param>
    /// <param name="ct">Cancels the request.</param>
    private static async Task<IResult> Qa(Guid id, QaRequest req, TicketsDbContext db, IProjectAccess accessor, IProjectsApi projects, ICurrentUser me, CancellationToken ct)
    {
        if (!me.IsAuthenticated)
        {
            return Results.Problem(statusCode: 401, title: "Sign in first.");
        }

        var t = await db.Tickets.FirstOrDefaultAsync(x => x.Id == id, ct);
        var access = t is null ? null : await accessor.GetAsync(t.ProjectId, ct);
        if (t is null || access is null)
        {
            return PermissionFilters.NotFound();
        }

        if (!access.Can(Permissions.TicketQa))
        {
            return access.IsArchived ? PermissionFilters.Archived() : PermissionFilters.Forbidden();
        }

        var pass = req.Result == "Pass";
        var note = Blank(req.Note);
        if (!pass && req.Result != "Fail")
        {
            return Invalid("result", "Choose Pass or Fail.");
        }

        if (!pass && note is not { Length: <= 1000 })
        {
            return Invalid("note", "Say what failed (up to 1000 characters).");
        }

        var statuses = await projects.GetStatusesAsync(t.ProjectId, ct);
        var current = statuses.FirstOrDefault(s => s.Id == t.StatusId);
        if (current is null || !(QaStates.IsReadyForQa(current.Name) || QaStates.IsInQa(current.Name)))
        {
            return Results.Problem(statusCode: 409, title: "Only tickets in Ready for QA or In QA can pass or fail.");
        }

        var target = pass
            ? statuses.FirstOrDefault(s => QaStates.IsVerified(s.Name)) ?? statuses.FirstOrDefault(s => s.Category == Projects.Domain.StatusCategory.Done)
            : statuses.FirstOrDefault(s => QaStates.IsReopened(s.Name)) ?? QaStates.BackToWork(statuses);
        if (target is null)
        {
            return Results.Problem(statusCode: 409, title: pass ? "This workflow has no Done status." : "This workflow has no In progress status.");
        }

        t.StatusId = target.Id;
        t.UpdatedAt = DateTimeOffset.UtcNow;
        db.Outbox.Add(new TicketChanged(t.Id, me.Name, t.UpdatedAt,
            [new FieldChange("Status", current.Name, target.Name), new FieldChange("QA", null, pass ? "Passed" : $"Failed: {note}")], me.UserId));
        await StatusChangedAsync(t, access.Key, current.Name, target.Name, db, me, ct);
        if (!pass && t.AssigneeUserId is { } assignee && assignee != me.UserId)
        {
            db.Outbox.Add(new QaFailed(t.Id, $"{access.Key}-{t.Number}", t.Title, assignee, note!, me.Name, t.UpdatedAt));
        }

        await db.SaveChangesAsync(ct);
        return Results.NoContent();
    }

    /// <summary>Null when the user may assign this person; else a problem (not a member, or only self-assign allowed).</summary>
    /// <param name="access">The caller's project access.</param>
    /// <param name="me">The signed-in user.</param>
    /// <param name="people">Joined project members.</param>
    /// <param name="assignee">The proposed assignee.</param>
    private static IResult? CheckAssignee(ProjectAccess access, ICurrentUser me, IReadOnlyList<PersonInfo> people, Guid assignee)
    {
        if (people.All(p => p.UserId != assignee || !p.Active))
        {
            return Invalid("assigneeUserId", "The assignee must be a member of this project.");
        }

        return access.Can(Permissions.TicketAssignAny) || (assignee == me.UserId && access.Can(Permissions.TicketAssignSelf)) ? null : Forbidden();
    }

    /// <summary>The ticket as the capacity check sees it.</summary>
    /// <param name="t">The ticket.</param>
    private static AssignSubject Subject(Ticket t) => new(t.Id, t.Title, t.Labels, t.Hours, t.SprintId, t.DueDate);

    /// <summary>403 problem: the user may only assign themselves.</summary>
    private static IResult Forbidden() => Results.Problem(statusCode: 403, title: "You can assign tickets only to yourself.");

    /// <summary>Error text when points or hours are out of range, else null.</summary>
    /// <param name="points">Story points.</param>
    /// <param name="hours">Estimated hours.</param>
    private static string? ValidateNumbers(decimal? points, decimal? hours) =>
        points is < 0 or > 1000 ? "Points must be between 0 and 1000."
        : hours is < 0 or > 10000 ? "Hours must be between 0 and 10000."
        : null;

    /// <summary>Trimmed, lower-case, unique labels (max 20, 40 chars each).</summary>
    /// <param name="labels">Labels as sent.</param>
    private static List<string> CleanLabels(string[]? labels) =>
        (labels ?? []).Select(l => l.Trim().ToLowerInvariant()).Where(l => l.Length is > 0 and <= 40).Distinct().Take(20).ToList();

    /// <summary>Display name of a member, "Former member" if they left, null when unassigned.</summary>
    /// <param name="people">Joined project members.</param>
    /// <param name="userId">The user.</param>
    internal static string? NameOf(IReadOnlyList<PersonInfo> people, Guid? userId) =>
        userId is null ? null : people.FirstOrDefault(p => p.UserId == userId)?.Name ?? "Former member";

    /// <summary>A field value as text for the activity log.</summary>
    /// <param name="value">The field value.</param>
    private static string? Show(object? value) => value switch
    {
        null => null,
        DateOnly d => d.ToString("d MMM yyyy", CultureInfo.InvariantCulture),
        decimal m => m.ToString("0.##", CultureInfo.InvariantCulture),
        _ => Blank(value.ToString()),
    };

    /// <summary>Validation problem for one field.</summary>
    /// <param name="field">Form field name.</param>
    /// <param name="message">Text shown under the field.</param>
    internal static IResult Invalid(string field, string message) =>
        Results.ValidationProblem(new Dictionary<string, string[]> { [field] = [message] });

    /// <summary>Trimmed text, or null when empty.</summary>
    /// <param name="s">Text from the form.</param>
    internal static string? Blank(string? s) => string.IsNullOrWhiteSpace(s) ? null : s.Trim();
}
