using System.Text.RegularExpressions;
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

/// <summary>Whose work, and when; bound from the query string of every insights endpoint.</summary>
/// <param name="Scope">Dashboard scope; none = Project when a project is given, else Portfolio.</param>
/// <param name="ProjectId">Only this project.</param>
/// <param name="TeamId">Only this team's work.</param>
/// <param name="From">First day; none = 30 days up to the last day.</param>
/// <param name="To">Last day; none = today.</param>
/// <param name="Today">The browser's local date.</param>
public sealed record InsightParams(DashboardScope? Scope, Guid? ProjectId, Guid? TeamId, DateOnly? From, DateOnly? To, DateOnly? Today);

/// <summary>A layout to save.</summary>
/// <param name="Widgets">The widgets, in order.</param>
public sealed record LayoutRequest(WidgetPlace[]? Widgets);

/// <summary>Insights widgets, deep dive, dashboard layout, activity feeds and time in status (FR-7.1, 7.5, 8.1, 8.3, 8.4, 8.5, 15.5).</summary>
public static partial class InsightEndpoints
{
    /// <summary>Longest range a chart covers.</summary>
    private const int MaxDays = 366;

    /// <summary>Maps /api/insights/*, /api/dashboard/layout, the feeds and /api/tickets/{id}/times.</summary>
    /// <param name="app">The route builder.</param>
    public static void MapInsightEndpoints(this IEndpointRouteBuilder app)
    {
        var api = app.MapGroup("/api").AddEndpointFilter(async (ctx, next) =>
            ctx.HttpContext.User.Identity?.IsAuthenticated == true ? await next(ctx) : Results.Problem(statusCode: 401, title: "Sign in first."));
        var g = api.MapGroup("/insights");
        g.MapGet("/cycle", async ([AsParameters] InsightParams p, HttpContext http, InsightQueries q, CancellationToken ct) =>
            Found(await q.CycleAsync(await RangeAsync(p, http, ct), ct)));
        g.MapGet("/milestones", async ([AsParameters] InsightParams p, HttpContext http, InsightQueries q, CancellationToken ct) =>
            await RangeAsync(p, http, ct) is var r ? Found(await q.MilestonesAsync(r.Scope, r.ProjectId, r.Today, ct)) : null);
        g.MapGet("/flow", async ([AsParameters] InsightParams p, HttpContext http, InsightQueries q, CancellationToken ct) =>
            Found(await q.FlowAsync(await RangeAsync(p, http, ct), ct)));
        g.MapGet("/table", async (InsightMetric? metric, InsightGroup? by, [AsParameters] InsightParams p, HttpContext http, InsightQueries q, CancellationToken ct) =>
            Found(await q.TableAsync(metric ?? InsightMetric.Cycle, by ?? InsightGroup.Project, await RangeAsync(p, http, ct), ct)));
        g.MapGet("/table.csv", async (InsightMetric? metric, InsightGroup? by, [AsParameters] InsightParams p, HttpContext http, InsightQueries q, CancellationToken ct) =>
        {
            var (m, b) = (metric ?? InsightMetric.Cycle, by ?? InsightGroup.Project);
            return await q.TableAsync(m, b, await RangeAsync(p, http, ct), ct) is { } table
                ? Results.File(Csv.Bytes(InsightQueries.TableCsv(table, m, b)), "text/csv; charset=utf-8", $"{m}-by-{b}.csv".ToLowerInvariant())
                : PermissionFilters.NotFound();
        });
        g.MapGet("/tickets", async (InsightMetric? metric, InsightGroup? by, string? value, decimal? over, decimal? upTo, int? page, [AsParameters] InsightParams p, HttpContext http, InsightQueries q, CancellationToken ct) =>
            Found(await q.TicketsAsync(metric ?? InsightMetric.Cycle, by, value, over, upTo, Math.Clamp(page ?? 0, 0, 10_000), await RangeAsync(p, http, ct), ct)));

        // The caller's own layout only: the user id never comes from the request.
        api.MapGet("/dashboard/layout", async (DashboardScope? scope, TicketsDbContext db, ICurrentUser me, CancellationToken ct) =>
            Results.Ok(new { Widgets = await Mine(db, me, scope).Select(l => l.Widgets).FirstOrDefaultAsync(ct) }));
        api.MapPut("/dashboard/layout", SaveLayout);
        api.MapDelete("/dashboard/layout", async (DashboardScope? scope, TicketsDbContext db, ICurrentUser me, CancellationToken ct) =>
        {
            await Mine(db, me, scope).ExecuteDeleteAsync(ct);
            return Results.NoContent();
        });

        app.MapGet("/api/projects/{projectId:guid}/feed", async (Guid projectId, Guid? before, InsightQueries q, CancellationToken ct) =>
            Results.Ok(await q.FeedAsync(projectId, null, before, ct))).RequireProjectPermission(Permissions.ProjectView);
        app.MapGet("/api/people/{userId:guid}/feed", async (Guid userId, Guid? before, InsightQueries q, IOrgsApi orgs, CancellationToken ct) =>
            (await orgs.GetMembersAsync(ct, deactivated: true)).Any(m => m.UserId == userId) ? Results.Ok(await q.FeedAsync(null, userId, before, ct)) : PermissionFilters.NotFound())
            .RequireOrgPermission(Permissions.OrgMembersView);
        api.MapGet("/tickets/{id:guid}/times", Times);
    }

    private static IQueryable<DashboardLayout> Mine(TicketsDbContext db, ICurrentUser me, DashboardScope? scope)
    {
        var (user, name) = (me.UserId, (scope ?? DashboardScope.Portfolio).ToString());
        return db.DashboardLayouts.Where(l => l.UserId == user && l.Scope == name);
    }

    private static async Task<IResult> SaveLayout(DashboardScope? scope, LayoutRequest req, TicketsDbContext db, ICurrentUser me, CancellationToken ct)
    {
        var widgets = req.Widgets ?? [];
        // The web app owns the list of widgets; the server keeps only what can be a name and a size.
        if (widgets.Length > 40 || widgets.Any(w => w.Width is < 1 or > 3 || !WidgetId().IsMatch(w.Id ?? "")) || widgets.DistinctBy(w => w.Id).Count() != widgets.Length)
        {
            return TicketEndpoints.Invalid("widgets", "This layout can't be saved.");
        }

        var row = await Mine(db, me, scope).FirstOrDefaultAsync(ct);
        if (row is null)
        {
            row = new DashboardLayout { UserId = me.UserId, Scope = (scope ?? DashboardScope.Portfolio).ToString() };
            db.DashboardLayouts.Add(row);
        }

        row.Widgets = [.. widgets];
        await db.SaveChangesAsync(ct);
        return Results.NoContent();
    }

    private static async Task<IResult> Times(Guid id, TicketsDbContext db, FlowRecorder flow, IProjectAccess access, TimeProvider time, CancellationToken ct)
    {
        var t = await db.Tickets.AsNoTracking().FirstOrDefaultAsync(x => x.Id == id, ct);
        if (t is null || await access.GetAsync(t.ProjectId, ct) is null)
        {
            return PermissionFilters.NotFound();
        }

        // Worked out from the history, so a move made a second ago is already in it.
        var names = await flow.CategoriesAsync(t.ProjectId, ct);
        var stays = FlowTimes.Stays(t.CreatedAt, names.Name(t.StatusId), (await flow.MovesAsync(db.Tickets.Where(x => x.Id == id), ct))[id]);
        var (started, done) = FlowTimes.FirstTimes(stays, names.Of);
        var now = time.GetUtcNow();
        return Results.Ok(new
        {
            LeadDays = FlowTimes.Days(t.CreatedAt, done),
            CycleDays = FlowTimes.Days(started, done),
            Statuses = stays.GroupBy(s => s.Status, StringComparer.OrdinalIgnoreCase).Where(g => names.Of(g.Key) != Projects.Domain.StatusCategory.Done).Select(g => new
            {
                Status = g.Key,
                Days = Math.Round((decimal)g.Sum(s => ((s.To ?? now) - s.From).TotalDays), 1, MidpointRounding.AwayFromZero),
                Current = g.Any(s => s.To is null),
            }),
            CodingDays = FlowTimes.Days(t.FirstCommitAt, t.PrOpenedAt),
            ReviewDays = FlowTimes.Days(t.PrOpenedAt, t.PrMergedAt),
            QaDays = FlowTimes.Days(t.PrMergedAt, t.VerifiedAt),
        });
    }

    private static async Task<InsightRange> RangeAsync(InsightParams p, HttpContext http, CancellationToken ct)
    {
        var today = await WorkEndpoints.TodayAsync(p.Today, http, ct);
        var to = p.To ?? today;
        var from = p.From is { } f && f <= to ? f : to.AddDays(-29);
        from = from < to.AddDays(-MaxDays) ? to.AddDays(-MaxDays) : from;
        return new InsightRange(p.Scope ?? (p.ProjectId is null ? DashboardScope.Portfolio : DashboardScope.Project), p.ProjectId, p.TeamId, from, to, today);
    }

    private static IResult Found(object? result) => result is null ? PermissionFilters.NotFound() : Results.Ok(result);

    [GeneratedRegex("^[a-z][a-z-]{1,29}$")]
    private static partial Regex WidgetId();
}
