using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.EntityFrameworkCore;
using Npgsql;
using Platform;
using Projects.Application;
using Tickets.Domain;
using Tickets.Infrastructure;

namespace Tickets.Endpoints;

/// <summary>Log time form.</summary>
/// <param name="Minutes">Duration in minutes (the SPA turns "1h 30m" into 90).</param>
/// <param name="Day">The day worked; null = today in the project's time zone.</param>
/// <param name="Note">Optional note.</param>
public sealed record LogTimeRequest(int Minutes, DateOnly? Day, string? Note);

/// <summary>Light time tracking (week 5 Task 4): log, edit, delete, one start/stop timer per user, and my week. No approvals or reports.</summary>
public static class TimeEndpoints
{
    /// <summary>Longest single entry or timer run.</summary>
    public const int MaxMinutes = 24 * 60;

    /// <summary>Maps /api/tickets/{id}/time, /api/tickets/{id}/timer and /api/time/*.</summary>
    /// <param name="app">The route builder.</param>
    public static void MapTimeEndpoints(this IEndpointRouteBuilder app)
    {
        var signedIn = app.MapGroup("/api").AddEndpointFilter(async (ctx, next) =>
            ctx.HttpContext.RequestServices.GetService(typeof(ICurrentUser)) is ICurrentUser { IsAuthenticated: true }
                ? await next(ctx)
                : Results.Problem(statusCode: 401, title: "Sign in first."));
        signedIn.MapGet("/tickets/{id:guid}/time", ForTicket);
        signedIn.MapPost("/tickets/{id:guid}/time", Log);
        signedIn.MapPost("/tickets/{id:guid}/timer", Start);
        signedIn.MapPut("/time/{entryId:guid}", Edit);
        signedIn.MapDelete("/time/{entryId:guid}", Delete);
        signedIn.MapGet("/time/timer", Timer);
        signedIn.MapPost("/time/timer/stop", Stop);
        signedIn.MapGet("/time/week", Week);
    }

    /// <summary>GET: the ticket's entries, total and estimate; canEdit per entry (own, or time.edit.any).</summary>
    private static async Task<IResult> ForTicket(Guid id, TicketsDbContext db, IProjectAccess accessor, ICurrentUser me, CancellationToken ct)
    {
        if (await TicketAsync(id, db, accessor, ct) is not var (t, access))
        {
            return PermissionFilters.NotFound();
        }

        var entries = await db.TimeEntries.Where(e => e.TicketId == id).OrderByDescending(e => e.Day).ThenByDescending(e => e.CreatedAt).ToListAsync(ct);
        return Results.Ok(new
        {
            EstimateHours = t.Hours,
            LoggedMinutes = entries.Sum(e => e.Minutes),
            CanLog = access.Can(Permissions.TicketEdit),
            Entries = entries.Select(e => new { e.Id, e.UserId, e.UserName, e.Day, e.Minutes, e.Note, CanEdit = CanChange(access, e, me) }),
        });
    }

    /// <summary>POST: logs time on the ticket (needs ticket.edit).</summary>
    private static async Task<IResult> Log(Guid id, LogTimeRequest req, TicketsDbContext db, IProjectAccess accessor, IProjectsApi projects, ICurrentUser me, CancellationToken ct)
    {
        if (await TicketAsync(id, db, accessor, ct) is not var (t, access))
        {
            return PermissionFilters.NotFound();
        }

        if (!access.Can(Permissions.TicketEdit))
        {
            return access.IsArchived ? PermissionFilters.Archived() : PermissionFilters.Forbidden();
        }

        var today = (await projects.GetSprintRulesAsync(t.ProjectId, ct)).Today;
        if (Check(req.Minutes, req.Day ?? today, req.Note, today) is { } error)
        {
            return error;
        }

        var entry = new TimeEntry
        {
            ProjectId = t.ProjectId, TicketId = t.Id, UserId = me.UserId, UserName = me.Name,
            Day = req.Day ?? today, Minutes = req.Minutes, Note = Blank(req.Note),
        };
        db.TimeEntries.Add(entry);
        await db.SaveChangesAsync(ct);
        return Results.Created($"/api/time/{entry.Id}", new { entry.Id });
    }

    /// <summary>PUT: changes duration, day and note of an entry (own, or time.edit.any for the PM).</summary>
    private static async Task<IResult> Edit(Guid entryId, LogTimeRequest req, TicketsDbContext db, IProjectAccess accessor, IProjectsApi projects, ICurrentUser me, CancellationToken ct)
    {
        var entry = await db.TimeEntries.FirstOrDefaultAsync(e => e.Id == entryId, ct);
        var access = entry is null ? null : await accessor.GetAsync(entry.ProjectId, ct);
        if (entry is null || access is null)
        {
            return PermissionFilters.NotFound();
        }

        if (!CanChange(access, entry, me))
        {
            return PermissionFilters.Forbidden();
        }

        var today = (await projects.GetSprintRulesAsync(entry.ProjectId, ct)).Today;
        var day = req.Day ?? entry.Day;
        if (Check(req.Minutes, day, req.Note, today) is { } error)
        {
            return error;
        }

        (entry.Minutes, entry.Day, entry.Note) = (req.Minutes, day, Blank(req.Note));
        await db.SaveChangesAsync(ct);
        return Results.NoContent();
    }

    /// <summary>DELETE: removes an entry (own, or time.edit.any).</summary>
    private static async Task<IResult> Delete(Guid entryId, TicketsDbContext db, IProjectAccess accessor, ICurrentUser me, CancellationToken ct)
    {
        var entry = await db.TimeEntries.FirstOrDefaultAsync(e => e.Id == entryId, ct);
        var access = entry is null ? null : await accessor.GetAsync(entry.ProjectId, ct);
        if (entry is null || access is null)
        {
            return PermissionFilters.NotFound();
        }

        if (!CanChange(access, entry, me))
        {
            return PermissionFilters.Forbidden();
        }

        db.TimeEntries.Remove(entry);
        await db.SaveChangesAsync(ct);
        return Results.NoContent();
    }

    /// <summary>POST …/timer: starts the user's timer on the ticket; 409 while another one runs.</summary>
    private static async Task<IResult> Start(Guid id, TicketsDbContext db, IProjectAccess accessor, ICurrentUser me, CancellationToken ct)
    {
        if (await TicketAsync(id, db, accessor, ct) is not var (t, access))
        {
            return PermissionFilters.NotFound();
        }

        if (!access.Can(Permissions.TicketEdit))
        {
            return PermissionFilters.Forbidden();
        }

        var userId = me.UserId;
        if (await db.Timers.AnyAsync(x => x.UserId == userId, ct))
        {
            return Running();
        }

        db.Timers.Add(new RunningTimer { UserId = userId, TicketId = t.Id, ProjectId = t.ProjectId });
        try
        {
            await db.SaveChangesAsync(ct);
        }
        catch (DbUpdateException ex) when (ex.InnerException is PostgresException { SqlState: PostgresErrorCodes.UniqueViolation })
        {
            return Running(); // a second tab started one at the same moment
        }

        return Results.NoContent();
    }

    /// <summary>GET /api/time/timer: the running timer with its ticket, or 204.</summary>
    private static async Task<IResult> Timer(TicketsDbContext db, IProjectsApi projects, ICurrentUser me, CancellationToken ct)
    {
        var userId = me.UserId;
        var timer = await db.Timers.AsNoTracking().FirstOrDefaultAsync(x => x.UserId == userId, ct);
        if (timer is null)
        {
            return Results.NoContent();
        }

        var t = await db.Tickets.AsNoTracking().Where(x => x.Id == timer.TicketId).Select(x => new { x.Number, x.Title }).FirstOrDefaultAsync(ct);
        var key = (await projects.GetVisibleProjectsAsync(ct)).FirstOrDefault(p => p.Id == timer.ProjectId)?.Key;
        return Results.Ok(new { timer.TicketId, timer.StartedAt, Key = key is null || t is null ? null : $"{key}-{t.Number}", t?.Title });
    }

    /// <summary>POST /api/time/timer/stop: turns the timer into an entry (at least 1 minute, at most 24 h) on today's date.</summary>
    private static async Task<IResult> Stop(TicketsDbContext db, IProjectsApi projects, ICurrentUser me, CancellationToken ct)
    {
        var userId = me.UserId;
        var timer = await db.Timers.FirstOrDefaultAsync(x => x.UserId == userId, ct);
        if (timer is null)
        {
            return Results.Problem(statusCode: 409, title: "No timer is running.");
        }

        var minutes = Math.Clamp((int)Math.Round((DateTimeOffset.UtcNow - timer.StartedAt).TotalMinutes), 1, MaxMinutes);
        var entry = new TimeEntry
        {
            ProjectId = timer.ProjectId, TicketId = timer.TicketId, UserId = userId, UserName = me.Name,
            Day = (await projects.GetSprintRulesAsync(timer.ProjectId, ct)).Today, Minutes = minutes,
        };
        db.TimeEntries.Add(entry);
        db.Timers.Remove(timer);
        await db.SaveChangesAsync(ct);
        return Results.Ok(new { entry.Id, entry.Minutes });
    }

    /// <summary>GET /api/time/week?start=yyyy-MM-dd: my entries for 7 days from start, with ticket keys.</summary>
    private static async Task<IResult> Week(DateOnly start, TicketsDbContext db, IProjectsApi projects, ICurrentUser me, CancellationToken ct)
    {
        var userId = me.UserId;
        var end = start.AddDays(6);
        var entries = await db.TimeEntries.Where(e => e.UserId == userId && e.Day >= start && e.Day <= end)
            .OrderBy(e => e.Day).ThenBy(e => e.CreatedAt).ToListAsync(ct);
        var ticketIds = entries.Select(e => e.TicketId).Distinct().ToList();
        var tickets = await db.Tickets.Where(t => ticketIds.Contains(t.Id)).ToDictionaryAsync(t => t.Id, t => new { t.Number, t.Title }, ct);
        var keys = (await projects.GetVisibleProjectsAsync(ct)).ToDictionary(p => p.Id, p => p.Key);
        return Results.Ok(entries.Select(e => new
        {
            e.Id, e.TicketId, e.Day, e.Minutes, e.Note,
            // A project the user can no longer see keeps their own hours but hides the ticket.
            Key = keys.TryGetValue(e.ProjectId, out var k) && tickets.TryGetValue(e.TicketId, out var t) ? $"{k}-{t.Number}" : null,
            Title = keys.ContainsKey(e.ProjectId) && tickets.TryGetValue(e.TicketId, out var t2) ? t2.Title : null,
        }));
    }

    /// <summary>The ticket and the user's access to its project; null when either is missing (→ 404).</summary>
    private static async Task<(Ticket, ProjectAccess)?> TicketAsync(Guid id, TicketsDbContext db, IProjectAccess accessor, CancellationToken ct)
    {
        var t = await db.Tickets.AsNoTracking().FirstOrDefaultAsync(x => x.Id == id, ct);
        return t is not null && await accessor.GetAsync(t.ProjectId, ct) is { } access ? (t, access) : null;
    }

    /// <summary>Own entry (while the user may still edit tickets), or time.edit.any (Project Manager).</summary>
    private static bool CanChange(ProjectAccess access, TimeEntry e, ICurrentUser me) =>
        access.Can(Permissions.TimeEditAny) || (e.UserId == me.UserId && access.Can(Permissions.TicketEdit));

    /// <summary>1 minute to 24 h, not after tomorrow, note up to 500 characters.</summary>
    private static IResult? Check(int minutes, DateOnly day, string? note, DateOnly today)
    {
        string? error =
            minutes is < 1 or > MaxMinutes ? "Enter a duration between 1 minute and 24 hours, e.g. 1h 30m." :
            day > today.AddDays(1) ? "You can't log time on a future day." :
            note?.Length > 500 ? "Keep the note under 500 characters." : null;
        return error is null ? null : Results.ValidationProblem(new Dictionary<string, string[]> { ["time"] = [error] });
    }

    /// <summary>409: a timer is already running.</summary>
    private static IResult Running() => Results.Problem(statusCode: 409, title: "A timer is already running. Stop it before starting another.");

    /// <summary>Trimmed text, or null when empty.</summary>
    private static string? Blank(string? s) => string.IsNullOrWhiteSpace(s) ? null : s.Trim();
}
