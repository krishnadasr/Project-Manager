using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.EntityFrameworkCore;
using Platform;
using Projects.Application;
using Projects.Domain;
using Tickets.Domain;
using Tickets.Infrastructure;

namespace Tickets.Endpoints;

/// <summary>Milestone or release form (create and edit send every field).</summary>
/// <param name="Name">Name.</param>
/// <param name="Description">What it is for.</param>
/// <param name="TargetDate">Target date.</param>
/// <param name="Status">Planned, active, released or done; null = Planned.</param>
/// <param name="Type">Milestone or release; null = Milestone.</param>
/// <param name="VersionTag">Release version tag.</param>
public sealed record MilestoneRequest(string? Name, string? Description, DateOnly? TargetDate, MilestoneStatus? Status, MilestoneType? Type, string? VersionTag);

/// <summary>FR-3.4: a project's milestones and releases with progress. Read = project view; write = sprint planners (Team Lead, PM).</summary>
public static class MilestoneEndpoints
{
    /// <summary>Maps /api/projects/{projectId}/milestones/*.</summary>
    /// <param name="app">The route builder.</param>
    public static void MapMilestoneEndpoints(this IEndpointRouteBuilder app)
    {
        var g = app.MapGroup("/api/projects/{projectId:guid}/milestones");
        g.MapGet("/", List).RequireProjectPermission(Permissions.ProjectView);
        g.MapGet("/{milestoneId:guid}", Get).RequireProjectPermission(Permissions.ProjectView);
        g.MapPost("/", Create).RequireProjectPermission(Permissions.SprintManage);
        g.MapPut("/{milestoneId:guid}", Edit).RequireProjectPermission(Permissions.SprintManage);
        g.MapDelete("/{milestoneId:guid}", Delete).RequireProjectPermission(Permissions.SprintManage);
    }

    /// <summary>Progress of a set of tickets: done / total, points, overdue (open past due date) and open bugs.</summary>
    /// <param name="Total">Tickets.</param>
    /// <param name="Done">Tickets done.</param>
    /// <param name="TotalPoints">Points.</param>
    /// <param name="DonePoints">Points done.</param>
    /// <param name="Overdue">Open tickets past their due date.</param>
    /// <param name="OpenBugs">Open bugs.</param>
    public sealed record Progress(int Total, int Done, decimal TotalPoints, decimal DonePoints, int Overdue, int OpenBugs);

    /// <summary>Works out progress from ticket rows.</summary>
    /// <param name="tickets">The milestone's tickets.</param>
    /// <param name="done">Done-category status ids.</param>
    /// <param name="today">Today in the user's time zone.</param>
    internal static Progress ProgressOf(IReadOnlyCollection<Ticket> tickets, IReadOnlySet<Guid> done, DateOnly today)
    {
        var open = tickets.Where(t => !done.Contains(t.StatusId)).ToList();
        return new Progress(
            tickets.Count, tickets.Count - open.Count, tickets.Sum(t => t.Points ?? 0), tickets.Where(t => done.Contains(t.StatusId)).Sum(t => t.Points ?? 0),
            open.Count(t => t.DueDate < today), open.Count(t => t.Type == TicketType.Bug));
    }

    /// <summary>GET …/milestones: every milestone and release with its progress, by target date.</summary>
    /// <param name="projectId">The project.</param>
    /// <param name="today">The browser's local date.</param>
    /// <param name="db">The module database.</param>
    /// <param name="projects">Projects module API.</param>
    /// <param name="ct">Cancels the request.</param>
    private static async Task<IResult> List(Guid projectId, DateOnly? today, TicketsDbContext db, IProjectsApi projects, TimeProvider time, CancellationToken ct)
    {
        var day = time.Today(today, (await projects.GetSprintRulesAsync(projectId, ct)).TimeZone);
        var done = await DoneAsync(projectId, projects, ct);
        var milestones = await db.Milestones.Where(m => m.ProjectId == projectId).OrderBy(m => m.TargetDate == null).ThenBy(m => m.TargetDate).ThenBy(m => m.Name).ToListAsync(ct);
        var tickets = (await db.Tickets.Where(t => t.ProjectId == projectId && t.MilestoneId != null).ToListAsync(ct)).ToLookup(t => t.MilestoneId!.Value);
        // "Tests passed" per release = pass rate of its newest run (the Releases table on the canvas).
        var runs = (await db.TestRuns.Where(r => r.ProjectId == projectId && r.MilestoneId != null).OrderByDescending(r => r.CreatedAt).Select(r => new { r.Id, r.MilestoneId }).ToListAsync(ct))
            .DistinctBy(r => r.MilestoneId).ToDictionary(r => r.MilestoneId!.Value, r => r.Id);
        var runIds = runs.Values.ToList();
        var results = (await db.TestResults.Where(x => runIds.Contains(x.RunId)).Select(x => new { x.RunId, x.Status }).ToListAsync(ct)).ToLookup(x => x.RunId, x => x.Status);
        return Results.Ok(milestones.Select(m => View(m, ProgressOf([.. tickets[m.Id]], done, day), day,
            runs.TryGetValue(m.Id, out var run) ? QaMath.Progress([.. results[run]]).PassRate : null)));
    }

    /// <summary>GET …/milestones/{milestoneId}: one milestone, its progress and its tickets.</summary>
    /// <param name="projectId">The project.</param>
    /// <param name="milestoneId">The milestone.</param>
    /// <param name="today">The browser's local date.</param>
    /// <param name="http">The current HTTP request.</param>
    /// <param name="db">The module database.</param>
    /// <param name="projects">Projects module API.</param>
    /// <param name="ct">Cancels the request.</param>
    private static async Task<IResult> Get(Guid projectId, Guid milestoneId, DateOnly? today, HttpContext http, TicketsDbContext db, IProjectsApi projects, TimeProvider time, CancellationToken ct)
    {
        var m = await db.Milestones.FirstOrDefaultAsync(x => x.Id == milestoneId && x.ProjectId == projectId, ct);
        if (m is null)
        {
            return PermissionFilters.NotFound();
        }

        var day = time.Today(today, (await projects.GetSprintRulesAsync(projectId, ct)).TimeZone);
        var key = http.ProjectAccess().Key;
        var done = await DoneAsync(projectId, projects, ct);
        var tickets = await db.Tickets.Where(t => t.MilestoneId == m.Id).OrderBy(t => t.Rank).Take(500).ToListAsync(ct);
        return Results.Ok(new
        {
            Milestone = View(m, ProgressOf(tickets, done, day), day),
            Tickets = tickets.Select(t => new { t.Id, Key = $"{key}-{t.Number}", t.Type, t.Title, t.StatusId, t.AssigneeUserId, t.Priority, t.Points, t.DueDate, Done = done.Contains(t.StatusId) }),
            Statuses = await projects.GetStatusesAsync(projectId, ct),
        });
    }

    /// <summary>POST …/milestones.</summary>
    /// <param name="projectId">The project.</param>
    /// <param name="req">The form.</param>
    /// <param name="db">The module database.</param>
    /// <param name="ct">Cancels the request.</param>
    private static async Task<IResult> Create(Guid projectId, MilestoneRequest req, TicketsDbContext db, CancellationToken ct)
    {
        var m = new Milestone { ProjectId = projectId, Name = "" };
        if (Apply(m, req) is { } error)
        {
            return error;
        }

        db.Milestones.Add(m);
        await db.SaveChangesAsync(ct);
        return Results.Created($"/api/projects/{projectId}/milestones/{m.Id}", new { m.Id });
    }

    /// <summary>PUT …/milestones/{milestoneId}: replaces every field.</summary>
    /// <param name="projectId">The project.</param>
    /// <param name="milestoneId">The milestone.</param>
    /// <param name="req">The form.</param>
    /// <param name="db">The module database.</param>
    /// <param name="ct">Cancels the request.</param>
    private static async Task<IResult> Edit(Guid projectId, Guid milestoneId, MilestoneRequest req, TicketsDbContext db, CancellationToken ct)
    {
        var m = await db.Milestones.FirstOrDefaultAsync(x => x.Id == milestoneId && x.ProjectId == projectId, ct);
        if (m is null)
        {
            return PermissionFilters.NotFound();
        }

        if (Apply(m, req) is { } error)
        {
            return error;
        }

        await db.SaveChangesAsync(ct);
        return Results.NoContent();
    }

    /// <summary>DELETE …/milestones/{milestoneId}: its tickets stay, without a milestone.</summary>
    /// <param name="projectId">The project.</param>
    /// <param name="milestoneId">The milestone.</param>
    /// <param name="db">The module database.</param>
    /// <param name="ct">Cancels the request.</param>
    private static async Task<IResult> Delete(Guid projectId, Guid milestoneId, TicketsDbContext db, CancellationToken ct)
    {
        if (await db.Milestones.Where(x => x.Id == milestoneId && x.ProjectId == projectId).ExecuteDeleteAsync(ct) == 0)
        {
            return PermissionFilters.NotFound();
        }

        await db.Tickets.Where(t => t.MilestoneId == milestoneId).ExecuteUpdateAsync(s => s.SetProperty(t => t.MilestoneId, (Guid?)null), ct);
        return Results.NoContent();
    }

    /// <summary>Validates the form into the milestone; returns the problem, or null when it is fine.</summary>
    /// <param name="m">The milestone to fill.</param>
    /// <param name="req">The form.</param>
    private static IResult? Apply(Milestone m, MilestoneRequest req)
    {
        var name = TicketEndpoints.Blank(req.Name);
        if (name is not { Length: <= 100 })
        {
            return TicketEndpoints.Invalid("name", "Give it a name (up to 100 characters).");
        }

        var description = TicketEndpoints.Blank(req.Description);
        if (description?.Length > 2000)
        {
            return TicketEndpoints.Invalid("description", "Keep the description under 2000 characters.");
        }

        var tag = TicketEndpoints.Blank(req.VersionTag);
        if (tag?.Length > 40)
        {
            return TicketEndpoints.Invalid("versionTag", "Keep the version tag under 40 characters.");
        }

        if (req.Status == MilestoneStatus.Missed)
        {
            return TicketEndpoints.Invalid("status", "Missed is set by the date, not by hand.");
        }

        var type = req.Type ?? MilestoneType.Milestone;
        (m.Name, m.Description, m.TargetDate, m.Status, m.Type) = (name, description, req.TargetDate, req.Status ?? MilestoneStatus.Planned, type);
        m.VersionTag = type == MilestoneType.Release ? tag : null;
        return null;
    }

    /// <summary>A milestone as the API shows it.</summary>
    /// <param name="m">The milestone.</param>
    /// <param name="progress">Its progress.</param>
    /// <param name="today">Today in the user's time zone.</param>
    private static object View(Milestone m, Progress progress, DateOnly today, decimal? testsPassed = null) =>
        new { m.Id, m.Name, m.Description, m.TargetDate, Status = m.ShownStatus(today), SavedStatus = m.Status, m.Type, m.VersionTag, Progress = progress, TestsPassed = testsPassed };

    /// <summary>The project's Done-category status ids.</summary>
    /// <param name="projectId">The project.</param>
    /// <param name="projects">Projects module API.</param>
    /// <param name="ct">Cancels the request.</param>
    private static async Task<HashSet<Guid>> DoneAsync(Guid projectId, IProjectsApi projects, CancellationToken ct) =>
        [.. (await projects.GetStatusesAsync(projectId, ct)).Where(s => s.Category == StatusCategory.Done).Select(s => s.Id)];
}
