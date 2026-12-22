using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.EntityFrameworkCore;
using Npgsql;
using Platform;
using Projects.Application;
using Projects.Domain;
using Tickets.Application;
using Tickets.Domain;
using Tickets.Infrastructure;

namespace Tickets.Endpoints;

/// <summary>New sprint; every field is optional (name from the pattern, dates after the last sprint, length from settings).</summary>
/// <param name="Name">Sprint name.</param>
/// <param name="Goal">Sprint goal.</param>
/// <param name="StartDate">First day.</param>
/// <param name="EndDate">Last day (inclusive).</param>
public sealed record CreateSprintRequest(string? Name, string? Goal, DateOnly? StartDate, DateOnly? EndDate);

/// <summary>Edit sprint dialog (canvas EditSprint).</summary>
/// <param name="Name">Sprint name.</param>
/// <param name="Goal">Sprint goal.</param>
/// <param name="StartDate">First day.</param>
/// <param name="EndDate">Last day (inclusive).</param>
public sealed record EditSprintRequest(string Name, string? Goal, DateOnly StartDate, DateOnly EndDate);

/// <summary>Complete sprint dialog.</summary>
/// <param name="CarryOver">Where unfinished tickets go; null = the project's rule (must not be Ask).</param>
public sealed record CompleteSprintRequest(CarryOverRule? CarryOver);

public static class SprintEndpoints
{
    /// <summary>Maps /api/projects/{projectId}/sprints/* and the backlog (FR-5).</summary>
    /// <param name="app">The route builder.</param>
    public static void MapSprintEndpoints(this IEndpointRouteBuilder app)
    {
        var project = app.MapGroup("/api/projects/{projectId:guid}");
        project.MapGet("/backlog", Backlog).RequireProjectPermission(Permissions.ProjectView);

        var sprints = project.MapGroup("/sprints");
        sprints.MapGet("/", async (Guid projectId, TicketsDbContext db, CancellationToken ct) =>
            Results.Ok(await db.Sprints.Where(s => s.ProjectId == projectId).OrderBy(s => s.Number)
                .Select(s => new { s.Id, s.Number, s.Name, s.Goal, s.StartDate, s.EndDate, s.Status }).ToListAsync(ct)))
            .RequireProjectPermission(Permissions.ProjectView);
        sprints.MapGet("/active", Active).RequireProjectPermission(Permissions.ProjectView);
        project.MapGet("/health", Health).RequireProjectPermission(Permissions.ProjectView);
        sprints.MapPost("/", Create).RequireProjectPermission(Permissions.SprintManage);
        sprints.MapPut("/{sprintId:guid}", Edit).RequireProjectPermission(Permissions.SprintManage);
        sprints.MapPost("/{sprintId:guid}/start", Start).RequireProjectPermission(Permissions.SprintManage);
        sprints.MapPost("/{sprintId:guid}/complete", Complete).RequireProjectPermission(Permissions.SprintManage);
    }

    /// <summary>GET …/backlog: open sprints with their tickets and totals, then the ranked backlog (tickets in no sprint, not Done).</summary>
    /// <param name="projectId">The project.</param>
    /// <param name="http">The current HTTP request.</param>
    /// <param name="db">The module database.</param>
    /// <param name="projects">Projects module API.</param>
    /// <param name="ct">Cancels the request.</param>
    private static async Task<IResult> Backlog(Guid projectId, HttpContext http, TicketsDbContext db, IProjectsApi projects, WorkloadQueries workload, CancellationToken ct)
    {
        var access = http.ProjectAccess();
        var rules = await projects.GetSprintRulesAsync(projectId, ct);
        var statuses = await projects.GetStatusesAsync(projectId, ct);
        var people = await projects.GetPeopleAsync(projectId, ct);
        var done = SprintProgress.DoneIds(statuses);
        var open = await db.Sprints.Where(s => s.ProjectId == projectId && s.Status != SprintStatus.Completed)
            .OrderByDescending(s => s.Status == SprintStatus.Active).ThenBy(s => s.StartDate).ToListAsync(ct);
        var openIds = open.Select(s => s.Id).ToList();
        var inSprints = await db.Tickets.Where(t => t.SprintId != null && openIds.Contains(t.SprintId.Value)).OrderBy(t => t.Rank).ToListAsync(ct);
        var backlog = await db.Tickets.Where(t => t.ProjectId == projectId && t.SprintId == null && !done.Contains(t.StatusId))
            .OrderBy(t => t.Rank).Take(500).ToListAsync(ct);
        // Velocity: average points done in the last 3 completed sprints.
        var velocity = await db.Sprints.Where(s => s.ProjectId == projectId && s.Status == SprintStatus.Completed && s.DonePoints != null)
            .OrderByDescending(s => s.CompletedAt).Take(3).Select(s => s.DonePoints!.Value).ToListAsync(ct);

        // FR-5.2: hours committed vs what each person has.
        var load = new Dictionary<Guid, IReadOnlyList<PersonWeeks>>();
        foreach (var s in open)
        {
            load[s.Id] = await workload.SprintAsync(projectId, s, rules, people, ct);
        }

        // Row(t): one ticket as the backlog shows it.
        object Row(Ticket t) => new
        {
            t.Id, Key = $"{access.Key}-{t.Number}", t.Type, t.Title, t.StatusId,
            StatusName = statuses.FirstOrDefault(s => s.Id == t.StatusId)?.Name, Done = done.Contains(t.StatusId),
            t.AssigneeUserId, AssigneeName = people.FirstOrDefault(p => p.UserId == t.AssigneeUserId)?.Name,
            t.Points, t.Hours, OffScale = PointScales.IsOffScale(rules.PointScale, t.Points), t.Rank, Blocked = t.BlockedReason != null,
        };

        return Results.Ok(new
        {
            rules.Estimates,
            rules.PointScale,
            rules.LengthDays,
            rules.CarryOver,
            Capacity = velocity.Count == 0 ? (decimal?)null : Math.Round(velocity.Average(), 1),
            CanPlan = access.Can(Permissions.SprintManage),
            Sprints = open.Select(s =>
            {
                var tickets = inSprints.Where(t => t.SprintId == s.Id).ToList();
                return new
                {
                    s.Id, s.Number, s.Name, s.Goal, s.StartDate, s.EndDate, s.Status,
                    WorkingDays = SprintCalendar.WorkingDayCount(s.StartDate, s.EndDate, rules.WorkingDays, rules.Holidays),
                    Points = tickets.Sum(t => t.Points ?? 0),
                    Hours = tickets.Sum(t => t.Hours ?? 0),
                    DonePoints = tickets.Where(t => done.Contains(t.StatusId)).Sum(t => t.Points ?? 0),
                    Load = load[s.Id].Select(p => new { p.UserId, p.Name, p.Cells[0].Planned, p.Cells[0].Available, p.Cells[0].Percent, p.Cells[0].LeaveDays }),
                    Tickets = tickets.Select(Row),
                };
            }),
            Backlog = backlog.Select(Row),
        });
    }

    /// <summary>POST …/sprints: plans a new sprint after the last one (or on the next start day).</summary>
    /// <param name="projectId">The project.</param>
    /// <param name="req">Optional name, goal and dates.</param>
    /// <param name="db">The module database.</param>
    /// <param name="projects">Projects module API.</param>
    /// <param name="ct">Cancels the request.</param>
    private static async Task<IResult> Create(Guid projectId, CreateSprintRequest? req, TicketsDbContext db, IProjectsApi projects, CancellationToken ct)
    {
        var rules = await projects.GetSprintRulesAsync(projectId, ct);
        var sprint = await NewSprintAsync(db, projectId, rules, ct);
        var start = req?.StartDate ?? sprint.StartDate;
        var end = req?.EndDate ?? (req?.StartDate is { } s ? SprintCalendar.End(s, rules.LengthDays) : sprint.EndDate);
        if (Check(req?.Name ?? sprint.Name, req?.Goal, start, end) is { } invalid)
        {
            return invalid;
        }

        (sprint.Name, sprint.Goal, sprint.StartDate, sprint.EndDate) = (req?.Name?.Trim() ?? sprint.Name, Blank(req?.Goal), start, end);
        db.Sprints.Add(sprint);
        await db.SaveChangesAsync(ct);
        return Results.Created($"/api/projects/{projectId}/sprints/{sprint.Id}", new { sprint.Id, sprint.Name, sprint.StartDate, sprint.EndDate });
    }

    /// <summary>PUT …/sprints/{sprintId}: name, goal and dates of a planned or running sprint. Later planned sprints shift by the same number of days.</summary>
    /// <param name="projectId">The project.</param>
    /// <param name="sprintId">The sprint.</param>
    /// <param name="req">The dialog fields.</param>
    /// <param name="db">The module database.</param>
    /// <param name="ct">Cancels the request.</param>
    private static async Task<IResult> Edit(Guid projectId, Guid sprintId, EditSprintRequest req, TicketsDbContext db, CancellationToken ct)
    {
        var sprint = await db.Sprints.FirstOrDefaultAsync(s => s.Id == sprintId && s.ProjectId == projectId, ct);
        if (sprint is null)
        {
            return PermissionFilters.NotFound();
        }

        if (sprint.Status == SprintStatus.Completed)
        {
            return Results.Problem(statusCode: 409, title: "A completed sprint can't be changed.");
        }

        if (Check(req.Name, req.Goal, req.StartDate, req.EndDate) is { } invalid)
        {
            return invalid;
        }

        var shift = req.EndDate.DayNumber - sprint.EndDate.DayNumber;
        if (shift != 0)
        {
            var later = await db.Sprints.Where(s => s.ProjectId == projectId && s.Status == SprintStatus.Planned && s.Id != sprintId && s.StartDate > sprint.EndDate)
                .ToListAsync(ct);
            foreach (var s in later)
            {
                (s.StartDate, s.EndDate) = (s.StartDate.AddDays(shift), s.EndDate.AddDays(shift));
            }
        }

        (sprint.Name, sprint.Goal, sprint.StartDate, sprint.EndDate) = (req.Name.Trim(), Blank(req.Goal), req.StartDate, req.EndDate);
        await db.SaveChangesAsync(ct);
        return Results.NoContent();
    }

    /// <summary>POST …/sprints/{sprintId}/start: Planned → Active. Only one active sprint per project.</summary>
    /// <param name="projectId">The project.</param>
    /// <param name="sprintId">The sprint.</param>
    /// <param name="db">The module database.</param>
    /// <param name="projects">Projects module API.</param>
    /// <param name="ct">Cancels the request.</param>
    private static async Task<IResult> Start(Guid projectId, Guid sprintId, HttpContext http, TicketsDbContext db, IProjectsApi projects, CancellationToken ct)
    {
        var sprint = await db.Sprints.FirstOrDefaultAsync(s => s.Id == sprintId && s.ProjectId == projectId, ct);
        if (sprint is null)
        {
            return PermissionFilters.NotFound();
        }

        if (sprint.Status != SprintStatus.Planned)
        {
            return Results.Problem(statusCode: 409, title: "Only a planned sprint can be started.");
        }

        if (await db.Sprints.Where(s => s.ProjectId == projectId && s.Status == SprintStatus.Active).Select(s => s.Name).FirstOrDefaultAsync(ct) is { } running)
        {
            return OneActive(running);
        }

        var rules = await projects.GetSprintRulesAsync(projectId, ct);
        var tickets = await db.Tickets.Where(t => t.SprintId == sprintId).OrderBy(t => t.Number).Select(t => new { t.Number, t.Type, t.Points, t.Hours }).ToListAsync(ct);
        // FR-3.8. Sub-tasks are covered by their parent's points.
        if (rules.RequirePoints && tickets.Where(t => t.Points is null && t.Type is not (TicketType.SubTask or TicketType.Epic)).Select(t => $"{http.ProjectAccess().Key}-{t.Number}").ToList() is { Count: > 0 } missing)
        {
            return Results.Problem(statusCode: 409, type: "points-required", title: $"Every ticket needs points before the sprint starts. Missing: {string.Join(", ", missing.Take(10))}{(missing.Count > 10 ? $" and {missing.Count - 10} more" : "")}.");
        }

        sprint.Status = SprintStatus.Active;
        sprint.StartedAt = DateTimeOffset.UtcNow;
        sprint.CommittedPoints = tickets.Sum(t => t.Points ?? 0);
        sprint.CommittedHours = tickets.Sum(t => t.Hours ?? 0);
        await SprintProgress.SnapshotAsync(db, sprint, SprintProgress.DoneIds(await projects.GetStatusesAsync(projectId, ct)),
            rules.Today, ct);
        db.Outbox.Add(new SprintChanged(projectId));
        try
        {
            await db.SaveChangesAsync(ct);
        }
        catch (DbUpdateException ex) when (ex.InnerException is PostgresException { SqlState: PostgresErrorCodes.UniqueViolation })
        {
            return OneActive("Another sprint");
        }

        return Results.NoContent();
    }

    /// <summary>POST …/sprints/{sprintId}/complete: Active → Completed; unfinished tickets go to the next sprint or the backlog.</summary>
    /// <param name="projectId">The project.</param>
    /// <param name="sprintId">The sprint.</param>
    /// <param name="req">Carry-over choice (needed when the rule is Ask).</param>
    /// <param name="db">The module database.</param>
    /// <param name="projects">Projects module API.</param>
    /// <param name="me">The signed-in user.</param>
    /// <param name="ct">Cancels the request.</param>
    private static async Task<IResult> Complete(
        Guid projectId, Guid sprintId, CompleteSprintRequest? req, TicketsDbContext db, IProjectsApi projects, ICurrentUser me, CancellationToken ct)
    {
        var sprint = await db.Sprints.FirstOrDefaultAsync(s => s.Id == sprintId && s.ProjectId == projectId, ct);
        if (sprint is null)
        {
            return PermissionFilters.NotFound();
        }

        if (sprint.Status != SprintStatus.Active)
        {
            return Results.Problem(statusCode: 409, title: "Only the active sprint can be completed.");
        }

        var rules = await projects.GetSprintRulesAsync(projectId, ct);
        var rule = req?.CarryOver is { } chosen and not CarryOverRule.Ask ? chosen : rules.CarryOver;
        var done = SprintProgress.DoneIds(await projects.GetStatusesAsync(projectId, ct));
        var tickets = await db.Tickets.Where(t => t.SprintId == sprintId).ToListAsync(ct);
        var unfinished = tickets.Where(t => !done.Contains(t.StatusId)).ToList();
        if (rule == CarryOverRule.Ask && unfinished.Count > 0)
        {
            return Results.ValidationProblem(new Dictionary<string, string[]> { ["carryOver"] = ["Choose where the unfinished tickets go."] });
        }

        await using var tx = await db.Database.BeginTransactionAsync(ct);
        Sprint? next = null;
        if (rule == CarryOverRule.NextSprint && unfinished.Count > 0)
        {
            next = await db.Sprints.Where(s => s.ProjectId == projectId && s.Status == SprintStatus.Planned).OrderBy(s => s.StartDate).FirstOrDefaultAsync(ct);
            if (next is null)
            {
                next = await NewSprintAsync(db, projectId, rules, ct);
                db.Sprints.Add(next);
            }
        }

        // The completed sprint keeps its history: its summary, its burndown days, and a "Sprint" entry in each moved ticket's activity.
        await SprintProgress.SnapshotAsync(db, sprint, done, rules.Today, ct);
        var now = DateTimeOffset.UtcNow;
        foreach (var t in unfinished)
        {
            t.SprintId = next?.Id;
            t.UpdatedAt = now;
            db.Outbox.Add(new TicketChanged(t.Id, me.Name, now, [new FieldChange("Sprint", sprint.Name, next?.Name ?? "Backlog")], me.UserId));
        }

        sprint.Status = SprintStatus.Completed;
        sprint.CompletedAt = now;
        sprint.DonePoints = tickets.Where(t => done.Contains(t.StatusId)).Sum(t => t.Points ?? 0);
        sprint.CarriedOver = unfinished.Count;
        db.Outbox.Add(new SprintChanged(projectId));
        await db.SaveChangesAsync(ct);
        await tx.CommitAsync(ct);
        return Results.Ok(new { Moved = unfinished.Count, To = next?.Name ?? (unfinished.Count > 0 ? "Backlog" : null) });
    }

    /// <summary>GET …/sprints/active: the running sprint's numbers and burndown (ideal per working day, actual per day); 204 when none.</summary>
    /// <param name="projectId">The project.</param>
    /// <param name="db">The module database.</param>
    /// <param name="projects">Projects module API.</param>
    /// <param name="ct">Cancels the request.</param>
    private static async Task<IResult> Active(Guid projectId, TicketsDbContext db, IProjectsApi projects, CancellationToken ct)
    {
        var sprint = await db.Sprints.AsNoTracking().FirstOrDefaultAsync(s => s.ProjectId == projectId && s.Status == SprintStatus.Active, ct);
        if (sprint is null)
        {
            return Results.NoContent();
        }

        var rules = await projects.GetSprintRulesAsync(projectId, ct);
        var done = SprintProgress.DoneIds(await projects.GetStatusesAsync(projectId, ct));
        var hours = rules.Estimates == Estimates.HoursOnly;
        var tickets = await db.Tickets.Where(t => t.SprintId == sprint.Id).Select(t => new { t.StatusId, t.Points, t.Hours, t.BlockedReason }).ToListAsync(ct);
        var days = await db.SprintDays.Where(d => d.SprintId == sprint.Id).OrderBy(d => d.Day).ToListAsync(ct);
        var committed = (hours ? sprint.CommittedHours : sprint.CommittedPoints) ?? 0;
        var today = rules.Today;
        var ideal = SprintCalendar.Ideal(committed, sprint.StartDate, sprint.EndDate, rules.WorkingDays, rules.Holidays);
        // Actual for a day = the last snapshot on or before it (days without changes carry the value forward); future days stay empty.
        decimal? ActualOn(DateOnly day) => day > today ? null
            : days.LastOrDefault(d => d.Day <= day) is { } snap ? (hours ? snap.RemainingHours : snap.RemainingPoints)
            : days.Count > 0 ? (hours ? days[0].RemainingHours : days[0].RemainingPoints) : committed;
        // Scope for a day = all work in the sprint that day; rows from before week 5 have no total, so they show the commitment.
        decimal? ScopeOn(DateOnly day) => day > today ? null
            : days.LastOrDefault(d => d.Day <= day) is { } snap && (hours ? snap.TotalHours : snap.TotalPoints) is > 0 and var t ? t : committed;
        decimal Work(decimal? points, decimal? h) => (hours ? h : points) ?? 0;

        return Results.Ok(new
        {
            sprint.Id, sprint.Name, sprint.Goal, sprint.StartDate, sprint.EndDate,
            Unit = hours ? "hours" : "points",
            Committed = committed,
            Done = tickets.Where(t => done.Contains(t.StatusId)).Sum(t => Work(t.Points, t.Hours)),
            Remaining = tickets.Where(t => !done.Contains(t.StatusId)).Sum(t => Work(t.Points, t.Hours)),
            Blocked = tickets.Count(t => t.BlockedReason != null && !done.Contains(t.StatusId)),
            WorkingDays = SprintCalendar.WorkingDayCount(sprint.StartDate, sprint.EndDate, rules.WorkingDays, rules.Holidays),
            WorkingDaysLeft = today > sprint.EndDate ? 0
                : SprintCalendar.WorkingDayCount(today < sprint.StartDate ? sprint.StartDate : today, sprint.EndDate, rules.WorkingDays, rules.Holidays),
            Days = ideal.Select(i => new
            {
                Date = i.Day,
                Ideal = i.Remaining,
                Actual = ActualOn(i.Day),
                Scope = ScopeOn(i.Day),
                Working = rules.WorkingDays.Contains(i.Day.DayOfWeek) && !rules.Holidays.Contains(i.Day),
            }),
        });
    }

    /// <summary>GET …/health: the latest health row (computed now if the project has none yet) and the last 30 days for the trend.</summary>
    /// <param name="projectId">The project.</param>
    /// <param name="db">The module database.</param>
    /// <param name="health">Computes a missing row.</param>
    /// <param name="ct">Cancels the request.</param>
    private static async Task<IResult> Health(Guid projectId, TicketsDbContext db, HealthCalculator health, CancellationToken ct)
    {
        var history = await db.ProjectHealth.AsNoTracking().Where(h => h.ProjectId == projectId)
            .OrderByDescending(h => h.Day).Take(30).ToListAsync(ct);
        var latest = history.FirstOrDefault() ?? await health.RecomputeAsync(projectId, ct);
        return Results.Ok(new
        {
            latest.Score, latest.Band, latest.Lines, latest.ComputedAt,
            History = history.OrderBy(h => h.Day).Select(h => new { h.Day, h.Score }),
        });
    }

    /// <summary>A not-yet-saved sprint after the project's last one: next number, name from the pattern, default length.</summary>
    /// <param name="db">The module database.</param>
    /// <param name="projectId">The project.</param>
    /// <param name="rules">Sprint settings.</param>
    /// <param name="ct">Cancels the request.</param>
    private static async Task<Sprint> NewSprintAsync(TicketsDbContext db, Guid projectId, SprintRules rules, CancellationToken ct)
    {
        var last = await db.Sprints.Where(s => s.ProjectId == projectId).OrderByDescending(s => s.Number).FirstOrDefaultAsync(ct)
            ?? db.Sprints.Local.Where(s => s.ProjectId == projectId).MaxBy(s => s.Number);
        var number = (last?.Number ?? 0) + 1;
        var today = rules.Today;
        var start = last is not null && last.EndDate >= today ? last.EndDate.AddDays(1) : SprintCalendar.NextStart(today, rules.StartDay);
        return new Sprint
        {
            ProjectId = projectId,
            Number = number,
            Name = SprintCalendar.Name(rules.NamePattern, number),
            StartDate = start,
            EndDate = SprintCalendar.End(start, rules.LengthDays),
            Status = SprintStatus.Planned,
        };
    }

    /// <summary>Checks name, goal and dates (3 to 42 days); null when fine.</summary>
    /// <param name="name">Sprint name.</param>
    /// <param name="goal">Sprint goal.</param>
    /// <param name="start">First day.</param>
    /// <param name="end">Last day (inclusive).</param>
    private static IResult? Check(string? name, string? goal, DateOnly start, DateOnly end)
    {
        string? error =
            string.IsNullOrWhiteSpace(name) || name.Trim().Length > 60 ? "Name the sprint (up to 60 characters)." :
            goal?.Length > 500 ? "Keep the goal under 500 characters." :
            !SprintCalendar.IsValidLength(end.DayNumber - start.DayNumber + 1) ? "A sprint is 3 to 42 days long." : null;
        return error is null ? null : Results.ValidationProblem(new Dictionary<string, string[]> { ["sprint"] = [error] });
    }

    /// <summary>409: another sprint is running.</summary>
    /// <param name="running">Name of the active sprint.</param>
    private static IResult OneActive(string running) =>
        Results.Problem(statusCode: 409, title: $"{running} is still active. Complete it before starting another sprint.");

    /// <summary>Trimmed text, or null when empty.</summary>
    /// <param name="s">Text from the form.</param>
    private static string? Blank(string? s) => string.IsNullOrWhiteSpace(s) ? null : s.Trim();
}
