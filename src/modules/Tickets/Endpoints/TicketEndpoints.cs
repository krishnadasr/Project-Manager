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
using Tickets.Domain;
using Tickets.Infrastructure;
using JsonOptions = Microsoft.AspNetCore.Http.Json.JsonOptions;

namespace Tickets.Endpoints;

public sealed record CreateTicketRequest(
    TicketType Type, string Title, string? Description, Guid? StatusId, Guid? AssigneeUserId, Priority? Priority,
    decimal? Points, decimal? Hours, string[]? Labels, DateOnly? DueDate, Guid? ParentId,
    string? Steps, string? Expected, string? Actual, string? Environment, Severity? Severity);

public static class TicketEndpoints
{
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

    private static async Task<IResult> Create(
        Guid projectId, CreateTicketRequest req, HttpContext http, TicketsDbContext db, IProjectsApi projects, ICurrentUser me, CancellationToken ct)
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

        Guid? parentId = null;
        if (req.Type == TicketType.SubTask)
        {
            var parent = req.ParentId is { } pid ? await db.Tickets.FirstOrDefaultAsync(t => t.Id == pid && t.ProjectId == projectId, ct) : null;
            if (parent is null || parent.Type == TicketType.SubTask)
            {
                errors["parentId"] = ["A sub-task needs a parent story, task or bug in this project."];
            }

            parentId = parent?.Id;
        }

        if (ValidateNumbers(req.Points, req.Hours) is { } numberError)
        {
            errors["points"] = [numberError];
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
            ReporterUserId = me.UserId,
        };
        db.Tickets.Add(ticket);
        db.Outbox.Add(new TicketCreated(ticket.Id, projectId, me.Name, ticket.CreatedAt));
        if (ticket.AssigneeUserId is { } assigned && assigned != me.UserId)
        {
            db.Outbox.Add(new TicketAssigned(ticket.Id, $"{access.Key}-{ticket.Number}", title, assigned, me.UserId, me.Name, ticket.CreatedAt));
        }
        await db.SaveChangesAsync(ct);
        await tx.CommitAsync(ct);
        return Results.Created($"/api/tickets/{access.Key}-{ticket.Number}", new { ticket.Id, Key = $"{access.Key}-{ticket.Number}" });
    }

    private static async Task<IResult> List(Guid projectId, Guid? parentId, HttpContext http, TicketsDbContext db, CancellationToken ct)
    {
        var key = http.ProjectAccess().Key;
        var query = db.Tickets.Where(t => t.ProjectId == projectId);
        query = parentId is { } p ? query.Where(t => t.ParentId == p) : query;
        var rows = await query.OrderByDescending(t => t.Number).Take(500)
            .Select(t => new { t.Id, t.Number, t.Type, t.Title, t.StatusId, t.Rank, t.AssigneeUserId, t.Priority, t.Points, t.Hours, t.Labels, t.DueDate, t.ParentId, t.BlockedReason, t.BlockedAt })
            .ToListAsync(ct);
        return Results.Ok(rows.Select(t => new
        {
            t.Id, Key = $"{key}-{t.Number}", t.Type, t.Title, t.StatusId, t.Rank, t.AssigneeUserId, t.Priority, t.Points, t.Hours, t.Labels, t.DueDate, t.ParentId,
            t.BlockedReason, t.BlockedAt,
        }));
    }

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

        var parent = t.ParentId is { } pid ? await db.Tickets.Where(x => x.Id == pid).Select(x => new { x.Id, x.Number, x.Title }).FirstOrDefaultAsync(ct) : null;
        var subTasks = await db.Tickets.Where(x => x.ParentId == t.Id).OrderBy(x => x.Number)
            .Select(x => new { x.Id, x.Number, x.Title, x.StatusId, x.AssigneeUserId }).ToListAsync(ct);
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
            t.Steps,
            t.Expected,
            t.Actual,
            t.Environment,
            t.Severity,
            t.BlockedReason,
            t.BlockedAt,
            BlockedBy = blocker is null || blockerProject is null ? null : new { blocker.Id, Key = $"{blockerProject.Key}-{blocker.Number}", blocker.Title },
            t.ReporterUserId,
            t.CreatedAt,
            t.UpdatedAt,
            Parent = parent is null ? null : new { parent.Id, Key = $"{project.Key}-{parent.Number}", parent.Title },
            SubTasks = subTasks.Select(s => new { s.Id, Key = $"{project.Key}-{s.Number}", s.Title, s.StatusId, s.AssigneeUserId }),
            Statuses = await projects.GetStatusesAsync(projectId, ct),
            People = await projects.GetPeopleAsync(projectId, ct),
            project.Permissions,
        });
    }

    /// <summary>Fields present in the body change. Status needs transition rights, assignee needs assign rights; the rest needs edit rights.</summary>
    private static async Task<IResult> Update(
        Guid id, JsonObject body, TicketsDbContext db, IProjectAccess accessor, IProjectsApi projects, ICurrentUser me, IOptions<JsonOptions> json, CancellationToken ct)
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
        T? Read<T>(string name) => body[name] is { } node ? node.Deserialize<T>(opts) : default;
        var changes = new List<FieldChange>();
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
                if (reason is not null && t.BlockedReason is null)
                {
                    t.BlockedAt = DateTimeOffset.UtcNow;
                    db.Outbox.Add(new TicketBlocked(t.Id, $"{access.Key}-{t.Number}", t.Title, t.AssigneeUserId, me.UserId, me.Name, reason, t.BlockedAt.Value));
                }

                saveQuietly |= blockedBy != t.BlockedByTicketId; // a new "blocked by" alone still saves
                (t.BlockedReason, t.BlockedByTicketId) = (reason, blockedBy);
                t.BlockedAt = reason is null ? null : t.BlockedAt;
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
        }
        catch (JsonException)
        {
            return Results.Problem(statusCode: 400, title: "Some values are not in the right format.");
        }

        if (changes.Count > 0)
        {
            t.UpdatedAt = DateTimeOffset.UtcNow;
            db.Outbox.Add(new TicketChanged(t.Id, me.Name, t.UpdatedAt, changes));
        }

        if (changes.Count > 0 || saveQuietly)
        {
            await db.SaveChangesAsync(ct);
        }

        return Results.NoContent();
    }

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
    private static async Task<(Ticket Ticket, ProjectAccess Access)?> FindByKeyAsync(string key, TicketsDbContext db, IProjectAccess access, IProjectsApi projects, CancellationToken ct)
    {
        var dash = key.LastIndexOf('-');
        if (dash <= 0 || !int.TryParse(key[(dash + 1)..], NumberStyles.None, CultureInfo.InvariantCulture, out var number)
            || await projects.FindByKeyAsync(key[..dash], ct) is not { } projectId
            || await access.GetAsync(projectId, ct) is not { } project)
        {
            return null;
        }

        var t = await db.Tickets.AsNoTracking().FirstOrDefaultAsync(x => x.ProjectId == projectId && x.Number == number, ct);
        return t is null ? null : (t, project);
    }

    public sealed record QaRequest(string? Result, string? Note);

    /// <summary>FR-7 QA states: a ticket in Ready for QA passes (→ first Done status) or fails (→ In progress, note required).</summary>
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
        if (current is null || !QaStates.IsReadyForQa(current.Name))
        {
            return Results.Problem(statusCode: 409, title: "Only tickets in Ready for QA can pass or fail.");
        }

        var target = pass ? statuses.FirstOrDefault(s => s.Category == Projects.Domain.StatusCategory.Done) : QaStates.BackToWork(statuses);
        if (target is null)
        {
            return Results.Problem(statusCode: 409, title: pass ? "This workflow has no Done status." : "This workflow has no In progress status.");
        }

        t.StatusId = target.Id;
        t.UpdatedAt = DateTimeOffset.UtcNow;
        db.Outbox.Add(new TicketChanged(t.Id, me.Name, t.UpdatedAt,
            [new FieldChange("Status", current.Name, target.Name), new FieldChange("QA", null, pass ? "Passed" : $"Failed: {note}")]));
        await db.SaveChangesAsync(ct);
        return Results.NoContent();
    }

    private static IResult? CheckAssignee(ProjectAccess access, ICurrentUser me, IReadOnlyList<PersonInfo> people, Guid assignee)
    {
        if (people.All(p => p.UserId != assignee))
        {
            return Invalid("assigneeUserId", "The assignee must be a member of this project.");
        }

        return access.Can(Permissions.TicketAssignAny) || (assignee == me.UserId && access.Can(Permissions.TicketAssignSelf)) ? null : Forbidden();
    }

    private static IResult Forbidden() => Results.Problem(statusCode: 403, title: "You can assign tickets only to yourself.");

    private static string? ValidateNumbers(decimal? points, decimal? hours) =>
        points is < 0 or > 1000 ? "Points must be between 0 and 1000."
        : hours is < 0 or > 10000 ? "Hours must be between 0 and 10000."
        : null;

    private static List<string> CleanLabels(string[]? labels) =>
        (labels ?? []).Select(l => l.Trim().ToLowerInvariant()).Where(l => l.Length is > 0 and <= 40).Distinct().Take(20).ToList();

    private static string? NameOf(IReadOnlyList<PersonInfo> people, Guid? userId) =>
        userId is null ? null : people.FirstOrDefault(p => p.UserId == userId)?.Name ?? "Former member";

    private static string? Show(object? value) => value switch
    {
        null => null,
        DateOnly d => d.ToString("d MMM yyyy", CultureInfo.InvariantCulture),
        decimal m => m.ToString("0.##", CultureInfo.InvariantCulture),
        _ => Blank(value.ToString()),
    };

    private static IResult Invalid(string field, string message) =>
        Results.ValidationProblem(new Dictionary<string, string[]> { [field] = [message] });

    private static string? Blank(string? s) => string.IsNullOrWhiteSpace(s) ? null : s.Trim();
}
