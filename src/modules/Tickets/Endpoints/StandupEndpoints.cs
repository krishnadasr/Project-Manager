using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.EntityFrameworkCore;
using Platform;
using Projects.Application;
using Projects.Domain;
using Tickets.Application;
using Tickets.Domain;
using Tickets.Infrastructure;

namespace Tickets.Endpoints;

/// <summary>Today's standup update.</summary>
/// <param name="Done">Done today.</param>
/// <param name="Next">Next.</param>
/// <param name="Blockers">Blockers.</param>
public sealed record StandupRequest(string? Done, string? Next, string? Blockers);

/// <summary>
/// FR-9.4 async standup. The draft is built only from tickets and logged time: private to-dos are never read here,
/// so they reach a standup only if the user types them in.
/// </summary>
public static class StandupEndpoints
{
    /// <summary>Maps /api/standup (my draft and update) and /api/projects/{projectId}/standup (the team page).</summary>
    /// <param name="app">The route builder.</param>
    public static void MapStandupEndpoints(this IEndpointRouteBuilder app)
    {
        var mine = app.MapGroup("/api/standup").AddEndpointFilter(async (ctx, next) =>
            ctx.HttpContext.RequestServices.GetService(typeof(ICurrentUser)) is ICurrentUser { IsAuthenticated: true }
                ? await next(ctx)
                : Results.Problem(statusCode: 401, title: "Sign in first."));
        mine.MapGet("/draft", Draft);
        mine.MapPut("/", Post);
        app.MapGet("/api/projects/{projectId:guid}/standup", Team).RequireProjectPermission(Permissions.ProjectView);
    }

    /// <summary>GET /api/standup/draft?today=: my posted update for the day (if any) and a pre-filled draft.</summary>
    private static async Task<IResult> Draft(DateOnly? today, HttpContext http, TicketsDbContext db, WorkQueries work, IUserClock clock, ICurrentUser me, CancellationToken ct)
    {
        var day = await WorkEndpoints.TodayAsync(today, http, ct);
        var userId = me.UserId;
        var posted = await db.Standups.Where(s => s.UserId == userId && s.Day == day).Select(s => new { s.Done, s.Next, s.Blockers, s.PostedAt }).FirstOrDefaultAsync(ct);
        var scope = await work.ScopeAsync(ct);
        var (zone, _) = await clock.GetAsync(userId, ct);
        var tz = TimeZoneInfo.TryFindSystemTimeZoneById(zone, out var z) ? z : TimeZoneInfo.Utc;
        var start = new DateTimeOffset(day.ToDateTime(TimeOnly.MinValue), tz.GetUtcOffset(day.ToDateTime(TimeOnly.MinValue))).ToUniversalTime();
        var end = start.AddDays(1);

        // Done today: my tickets now in a Done status that moved there today (Done, Verified).
        var doneIds = scope.DoneIds;
        var projectIds = scope.ProjectIds;
        var finished = await db.Tickets.Where(t => t.AssigneeUserId == userId && doneIds.Contains(t.StatusId) && projectIds.Contains(t.ProjectId)).Take(300).ToListAsync(ct);
        var finishedIds = finished.Select(t => t.Id).ToList();
        var movedToday = (await db.Activity.Where(a => finishedIds.Contains(a.TicketId) && a.At >= start && a.At < end && a.Kind == "Changed").ToListAsync(ct))
            .Where(a => a.Changes.Any(c => c.Field == "Status")).Select(a => a.TicketId).ToHashSet();
        var done = finished.Where(t => movedToday.Contains(t.Id)).Select(t => Line(scope.Item(t))).ToList();
        var logged = await db.TimeEntries.Where(e => e.UserId == userId && e.Day == day).GroupBy(e => e.TicketId)
            .Select(g => new { TicketId = g.Key, Minutes = g.Sum(e => e.Minutes) }).ToListAsync(ct);
        var loggedIds = logged.Select(l => l.TicketId).ToList();
        var loggedTickets = await db.Tickets.Where(t => loggedIds.Contains(t.Id) && projectIds.Contains(t.ProjectId)).ToDictionaryAsync(t => t.Id, ct);
        done.AddRange(logged.Where(l => loggedTickets.ContainsKey(l.TicketId))
            .Select(l => $"{Line(scope.Item(loggedTickets[l.TicketId]))} ({l.Minutes / 60}h {l.Minutes % 60:00}m logged)"));

        // Next: the Today bucket (tickets only, never to-dos or mentions), plus my tickets in progress. Blockers: my blocked tickets.
        var myDay = await work.MyDayAsync(day, ct);
        var working = scope.Projects.SelectMany(p => p.Statuses)
            .Where(s => s.Category == StatusCategory.InProgress && !QaStates.IsInReview(s.Name) && !QaStates.IsReadyForQa(s.Name) && !QaStates.IsInQa(s.Name))
            .Select(s => s.Name).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var next = myDay.Items.Where(i => i.Bucket == MyDayBucket.Today && i.Kind is "Ticket" or "Review" or "Qa" && i.BlockedReason is null)
            .Select(i => $"• {i.Key} {i.Title}")
            .Concat(myDay.Items.Where(i => i.Kind == "Ticket" && i.BlockedReason is null && i.Status is { } s && working.Contains(s)).Select(i => $"• {i.Key} {i.Title}"))
            .Distinct().Take(30).ToList();
        var blockers = myDay.Blocked.Select(b => $"{Line(b)}: {b.BlockedReason}").ToList();

        return Results.Ok(new
        {
            Day = day,
            Posted = posted,
            Draft = new { Done = Join(done.Distinct()), Next = Join(next), Blockers = Join(blockers) },
        });
    }

    /// <summary>PUT /api/standup?today=: posts (or edits) my update for the day; leads may get it in their digest.</summary>
    private static async Task<IResult> Post(DateOnly? today, StandupRequest req, HttpContext http, TicketsDbContext db, WorkQueries work, IProjectsApi projects, ICurrentUser me, CancellationToken ct)
    {
        var (done, next, blockers) = (TicketEndpoints.Blank(req.Done), TicketEndpoints.Blank(req.Next), TicketEndpoints.Blank(req.Blockers));
        if (done is { Length: > 4000 } || next is { Length: > 4000 } || blockers is { Length: > 2000 })
        {
            return Results.Problem(statusCode: 400, title: "Keep each part shorter (4000 characters; 2000 for blockers).");
        }

        if (done is null && next is null && blockers is null)
        {
            return TicketEndpoints.Invalid("done", "Write something before posting.");
        }

        var day = await WorkEndpoints.TodayAsync(today, http, ct);
        var userId = me.UserId;
        var update = await db.Standups.FirstOrDefaultAsync(s => s.UserId == userId && s.Day == day, ct);
        if (update is null)
        {
            update = new StandupUpdate { UserId = userId, Day = day, UserName = me.Name };
            db.Standups.Add(update);
        }

        (update.Done, update.Next, update.Blockers, update.UserName, update.PostedAt) = (done, next, blockers, me.Name, DateTimeOffset.UtcNow);
        var leads = new HashSet<Guid>();
        foreach (var p in (await work.ScopeAsync(ct)).Projects.Where(p => p.Role is not null))
        {
            leads.UnionWith((await projects.GetPeopleAsync(p.Id, ct)).Where(x => x.Role is ProjectRole.TeamLead or ProjectRole.ProjectManager).Select(x => x.UserId));
        }

        leads.Remove(userId);
        if (leads.Count > 0)
        {
            var summary = string.Join(" · ", new[] { done, next, blockers is null ? null : $"Blockers: {blockers}" }.OfType<string>());
            db.Outbox.Add(new StandupPosted(update.Id, me.Name, day, summary.Length > 280 ? summary[..280] + "…" : summary, [.. leads], update.PostedAt));
        }

        await db.SaveChangesAsync(ct);
        return Results.NoContent();
    }

    /// <summary>GET /api/projects/{projectId}/standup?day=: members' updates for the day, who is missing, and the project's blocked tickets.</summary>
    private static async Task<IResult> Team(
        Guid projectId, DateOnly? day, Guid? teamId, HttpContext http, TicketsDbContext db, IProjectsApi projects, Orgs.Application.IOrgsApi orgs, CancellationToken ct)
    {
        var date = day ?? (await projects.GetSprintRulesAsync(projectId, ct)).Today;
        var everyone = await projects.GetPeopleAsync(projectId, ct);
        var team = teamId is { } tid ? await orgs.GetTeamAsync(tid, ct) : null;
        if (teamId is not null && team is null)
        {
            return PermissionFilters.NotFound();
        }

        var people = everyone.Where(p => team?.Contains(p.UserId) ?? true).ToList();
        var ids = people.Select(p => p.UserId).ToList();
        var updates = await db.Standups.Where(s => s.Day == date && ids.Contains(s.UserId)).OrderBy(s => s.PostedAt)
            .Select(s => new { s.UserId, s.UserName, s.Done, s.Next, s.Blockers, s.PostedAt }).ToListAsync(ct);
        var posted = updates.Select(u => u.UserId).ToHashSet();
        var done = (await projects.GetStatusesAsync(projectId, ct)).Where(s => s.Category == StatusCategory.Done).Select(s => s.Id).ToList();
        var key = http.ProjectAccess().Key;
        var blocked = await db.Tickets.Where(t => t.ProjectId == projectId && t.BlockedReason != null && !done.Contains(t.StatusId)).OrderBy(t => t.BlockedAt).Take(100)
            .Select(t => new { t.Id, t.Number, t.Title, t.AssigneeUserId, t.BlockedReason, t.BlockedAt, t.EscalationLevel }).ToListAsync(ct);
        return Results.Ok(new
        {
            Day = date,
            Updates = updates,
            Missing = people.Where(p => p.Active && !posted.Contains(p.UserId)).Select(p => new { p.UserId, p.Name }),
            Blockers = blocked.Where(t => team is null || (t.AssigneeUserId is { } a && team.Contains(a))).Select(t => new
            {
                t.Id, Key = $"{key}-{t.Number}", t.Title, Assignee = TicketEndpoints.NameOf(people, t.AssigneeUserId), t.BlockedReason, t.BlockedAt, t.EscalationLevel,
            }),
        });
    }

    /// <summary>A bullet line for a ticket.</summary>
    private static string Line(WorkItem t) => $"• {t.Key} {t.Title}";

    /// <summary>Lines as one text block, or null.</summary>
    private static string? Join(IEnumerable<string> lines) => string.Join('\n', lines) is { Length: > 0 } s ? s : null;
}
