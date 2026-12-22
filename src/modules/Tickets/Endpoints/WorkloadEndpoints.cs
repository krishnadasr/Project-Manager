using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.EntityFrameworkCore;
using Orgs.Application;
using Platform;
using Projects.Application;
using Tickets.Application;
using Tickets.Domain;
using Tickets.Infrastructure;

namespace Tickets.Endpoints;

/// <summary>Hand over one project's work when someone is deactivated.</summary>
/// <param name="ProjectId">The project.</param>
/// <param name="ToUserId">Who takes the open tickets and the Project Manager or Team Lead role; null = tickets become unassigned.</param>
public sealed record HandOver(Guid ProjectId, Guid? ToUserId);

/// <summary>Deactivation wizard.</summary>
/// <param name="HandOvers">One entry per project.</param>
public sealed record DeactivateRequest(HandOver[]? HandOvers);

/// <summary>FR-6 workload and suggestions, a person's work (FR-2.4), and deactivation with hand-over (FR-1.4).</summary>
public static class WorkloadEndpoints
{
    /// <summary>Longest heatmap.</summary>
    private const int MaxWeeks = 12;

    /// <summary>Maps the routes.</summary>
    /// <param name="app">The route builder.</param>
    public static void MapWorkloadEndpoints(this IEndpointRouteBuilder app)
    {
        var load = app.MapGroup("/api/workload").AddEndpointFilter(async (ctx, next) =>
            ctx.HttpContext.User.Identity?.IsAuthenticated == true ? await next(ctx) : Results.Problem(statusCode: 401, title: "Sign in first."));
        load.MapGet("/", async (DateOnly? from, int? weeks, Guid? projectId, Guid? teamId, WorkloadQueries q, CancellationToken ct) =>
            await q.WeeksAsync(from, Math.Clamp(weeks ?? 6, 1, MaxWeeks), projectId, teamId, ct) is { } w ? Results.Ok(w) : PermissionFilters.NotFound());
        load.MapGet("/cell", async (Guid? userId, DateOnly? week, WorkloadQueries q, CancellationToken ct) =>
            userId is { } u && week is { } w && await q.CellAsync(u, w, ct) is { } tickets ? Results.Ok(tickets) : PermissionFilters.NotFound());

        app.MapGet("/api/projects/{projectId:guid}/assignees", Assignees).RequireProjectPermission(Permissions.TicketAssignSelf);
        app.MapGet("/api/people/{userId:guid}/work", PersonWork).RequireOrgPermission(Permissions.OrgMembersView);

        var member = app.MapGroup("/api/org/members/{userId:guid}");
        member.MapGet("/handover", Handover).RequireOrgPermission(Permissions.OrgMembersManage);
        member.MapPost("/deactivate", Deactivate).RequireOrgPermission(Permissions.OrgMembersManage);
        member.MapPost("/reactivate", async (Guid userId, IOrgsApi orgs, IProjectsApi projects, CancellationToken ct) =>
        {
            switch (await orgs.ReactivateAsync(userId, ct))
            {
                case null: return PermissionFilters.NotFound();
                case false: return Results.Problem(statusCode: 409, type: "plan-limit", title: "The Free plan allows up to 10 users. Upgrade, or deactivate someone else first.");
                default:
                    await projects.SetActiveAsync(userId, true, ct);
                    return Results.NoContent();
            }
        }).RequireOrgPermission(Permissions.OrgMembersManage);
    }

    /// <summary>GET …/assignees: who can take a ticket, with load and suggestions. A saved ticket's own values win; the query describes one being created.</summary>
    private static async Task<IResult> Assignees(
        Guid projectId, Guid? ticketId, string? title, string? labels, decimal? hours, DateOnly? dueDate, HttpContext http, TicketsDbContext db, WorkloadQueries q, CancellationToken ct)
    {
        var subject = new AssignSubject(null, title ?? "", (labels ?? "").Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries), hours, null, dueDate);
        if (ticketId is { } id)
        {
            var t = await db.Tickets.AsNoTracking().FirstOrDefaultAsync(x => x.Id == id && x.ProjectId == projectId, ct);
            if (t is null)
            {
                return PermissionFilters.NotFound();
            }

            subject = new AssignSubject(t.Id, t.Title, t.Labels, t.Hours, t.SprintId, t.DueDate);
        }

        return Results.Ok(await q.AssigneesAsync(http.ProjectAccess(), subject, ct));
    }

    /// <summary>GET /api/people/{userId}/work: their open tickets and latest changes, only in projects the caller can see.</summary>
    private static async Task<IResult> PersonWork(Guid userId, TicketsDbContext db, WorkQueries work, IOrgsApi orgs, CancellationToken ct)
    {
        if ((await orgs.GetMembersAsync(ct, deactivated: true)).All(m => m.UserId != userId))
        {
            return PermissionFilters.NotFound();
        }

        var scope = await work.ScopeAsync(ct);
        var ids = scope.ProjectIds;
        var open = await scope.Open(db.Tickets).Where(t => t.AssigneeUserId == userId).OrderBy(t => t.DueDate == null).ThenBy(t => t.DueDate).ThenByDescending(t => t.Priority).Take(20).ToListAsync(ct);
        var recent = await (from a in db.Activity
                            join t in db.Tickets on a.TicketId equals t.Id
                            where a.ActorUserId == userId && ids.Contains(t.ProjectId)
                            orderby a.At descending
                            select new { a.At, a.Kind, a.Changes, t.ProjectId, t.Number, t.Title }).Take(15).ToListAsync(ct);
        var keys = scope.Projects.ToDictionary(p => p.Id, p => p.Key);
        return Results.Ok(new
        {
            Open = scope.Items(open),
            Recent = recent.Select(a => new { a.At, a.Kind, Fields = a.Changes.Select(c => c.Field), Key = $"{keys[a.ProjectId]}-{a.Number}", a.Title }),
        });
    }

    /// <summary>GET …/handover: the person's projects with role, open tickets and who can take over.</summary>
    private static async Task<IResult> Handover(Guid userId, TicketsDbContext db, WorkQueries work, IOrgsApi orgs, IProjectsApi projects, CancellationToken ct)
    {
        if ((await orgs.GetMembersAsync(ct, deactivated: true)).All(m => m.UserId != userId))
        {
            return PermissionFilters.NotFound();
        }

        var open = await OpenByProjectAsync(userId, db, work, ct);
        return Results.Ok((await projects.GetSeatsAsync(userId, open.Keys, ct)).Select(s => new { s.ProjectId, s.Key, s.Name, s.Role, s.OnlyManager, s.Others, OpenTickets = open.GetValueOrDefault(s.ProjectId) }));
    }

    /// <summary>POST …/deactivate: checks the whole hand-over first, then ends the person's access, then moves their work. Safe to repeat if it stops half way.</summary>
    private static async Task<IResult> Deactivate(
        Guid userId, DeactivateRequest req, TicketsDbContext db, WorkQueries work, IOrgsApi orgs, IProjectsApi projects, ICurrentUser me, TimeProvider time, CancellationToken ct)
    {
        if ((await orgs.GetMembersAsync(ct, deactivated: true)).FirstOrDefault(m => m.UserId == userId) is not { } member)
        {
            return PermissionFilters.NotFound();
        }

        var to = (req.HandOvers ?? []).GroupBy(h => h.ProjectId).ToDictionary(g => g.Key, g => g.Last().ToUserId);
        var open = await OpenByProjectAsync(userId, db, work, ct);
        var seats = await projects.GetSeatsAsync(userId, open.Keys, ct);
        foreach (var s in seats)
        {
            var next = to.GetValueOrDefault(s.ProjectId);
            if (next is { } n && s.Others.All(o => o.UserId != n))
            {
                return TicketEndpoints.Invalid("handOvers", $"Pick an active member of {s.Name}.");
            }

            if (next is null && s is { OnlyManager: true, Others.Count: > 0 })
            {
                return TicketEndpoints.Invalid("handOvers", $"{s.Name} needs a new Project Manager.");
            }
        }

        switch (await orgs.DeactivateAsync(userId, me.UserId, ct))
        {
            case DeactivateOutcome.NotFound: return PermissionFilters.NotFound();
            case DeactivateOutcome.Forbidden: return PermissionFilters.Forbidden();
            case DeactivateOutcome.Self: return Results.Problem(statusCode: 409, title: "You can't deactivate yourself. Ask another admin.");
            case DeactivateOutcome.LastOwner: return Results.Problem(statusCode: 409, title: "An organization needs at least one active Owner.");
        }

        await db.Timers.Where(t => t.UserId == userId).ExecuteDeleteAsync(ct);
        var scope = await work.ScopeAsync(ct);
        var (now, name) = (time.GetUtcNow(), member.Name);
        foreach (var s in seats)
        {
            var next = to.GetValueOrDefault(s.ProjectId);
            var toName = s.Others.FirstOrDefault(o => o.UserId == next)?.Name;
            foreach (var t in await scope.Open(db.Tickets).Where(t => t.ProjectId == s.ProjectId && t.AssigneeUserId == userId).ToListAsync(ct))
            {
                (t.AssigneeUserId, t.UpdatedAt) = (next, now);
                db.Outbox.Add(new TicketChanged(t.Id, me.Name, now, [new FieldChange("Assignee", name, toName)], me.UserId));
            }

            await db.SaveChangesAsync(ct);
            if (next is { } n)
            {
                await projects.HandOverAsync(s.ProjectId, userId, n, ct);
            }
        }

        await projects.SetActiveAsync(userId, false, ct);
        return Results.NoContent();
    }

    private static async Task<Dictionary<Guid, int>> OpenByProjectAsync(Guid userId, TicketsDbContext db, WorkQueries work, CancellationToken ct) =>
        await (await work.ScopeAsync(ct)).Open(db.Tickets).Where(t => t.AssigneeUserId == userId).GroupBy(t => t.ProjectId)
            .Select(g => new { g.Key, Count = g.Count() }).ToDictionaryAsync(g => g.Key, g => g.Count, ct);
}
