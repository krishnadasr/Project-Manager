using System.Text;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.EntityFrameworkCore;
using Platform;
using Projects.Application;
using Tickets.Application;
using Tickets.Domain;
using Tickets.Infrastructure;

namespace Tickets.Endpoints;

/// <summary>Saves a view (FR-5.4).</summary>
/// <param name="Name">Name, 1–80 characters.</param>
/// <param name="Kind">board, list, table, calendar or timeline.</param>
/// <param name="Query">Filter, columns and swimlanes as the page's URL query.</param>
/// <param name="Shared">Shared with the project (needs a role that can create tickets), else private.</param>
public sealed record SaveViewRequest(string? Name, string? Kind, string? Query, bool Shared);

/// <summary>
/// Saved views and the filtered ticket reads behind them (FR-5.4): a view link and the CSV export apply the filter on the server, inside the
/// project the user can open, so a link never shows (or counts) tickets the user can't see.
/// </summary>
public static class ViewEndpoints
{
    private static readonly HashSet<string> Kinds = ["board", "list", "table", "calendar", "timeline"];

    /// <summary>Maps the routes.</summary>
    /// <param name="app">The route builder.</param>
    public static void MapViewEndpoints(this IEndpointRouteBuilder app)
    {
        var p = app.MapGroup("/api/projects/{projectId:guid}");
        p.MapGet("/views", List).RequireProjectPermission(Permissions.ProjectView);
        p.MapPost("/views", Save).RequireProjectPermission(Permissions.ProjectView);
        p.MapGet("/tickets/export.csv", Export).RequireProjectPermission(Permissions.ProjectView);
        app.MapDelete("/api/views/{id:guid}", Delete);
        app.MapGet("/api/views/{id:guid}/tickets", Tickets);
    }

    /// <summary>GET …/views: my private views and the project's shared ones.</summary>
    private static async Task<IResult> List(Guid projectId, TicketsDbContext db, ICurrentUser me, CancellationToken ct)
    {
        var userId = me.UserId;
        return Results.Ok(await db.SavedViews.Where(v => v.ProjectId == projectId && (v.Shared || v.OwnerUserId == userId))
            .OrderBy(v => v.Name).Select(v => new { v.Id, v.Name, v.Kind, v.Query, v.Shared, Mine = v.OwnerUserId == userId }).ToListAsync(ct));
    }

    /// <summary>POST …/views: saves the current view. Anyone who can open the project saves private views; sharing needs ticket.create.</summary>
    private static async Task<IResult> Save(Guid projectId, SaveViewRequest req, HttpContext http, TicketsDbContext db, ICurrentUser me, CancellationToken ct)
    {
        var name = req.Name?.Trim() ?? "";
        if (name.Length is 0 or > 80 || !Kinds.Contains(req.Kind ?? "") || (req.Query?.Length ?? 0) > 2000)
        {
            return Results.ValidationProblem(new Dictionary<string, string[]> { ["name"] = ["Give the view a name (up to 80 characters)."] });
        }

        if (req.Shared && !http.ProjectAccess().Can(Permissions.TicketCreate))
        {
            return Results.Problem(statusCode: 403, title: "Only project members who can create tickets share views.");
        }

        var view = new SavedView { ProjectId = projectId, OwnerUserId = me.UserId, Name = name, Kind = req.Kind!, Query = (req.Query ?? "").TrimStart('?'), Shared = req.Shared };
        db.SavedViews.Add(view);
        await db.SaveChangesAsync(ct);
        return Results.Ok(new { view.Id, view.Name, view.Kind, view.Query, view.Shared, Mine = true });
    }

    /// <summary>DELETE /api/views/{id}: the owner, or a project manager for a shared view.</summary>
    private static async Task<IResult> Delete(Guid id, TicketsDbContext db, ICurrentUser me, IProjectAccess access, CancellationToken ct)
    {
        var view = await db.SavedViews.FirstOrDefaultAsync(v => v.Id == id, ct);
        if (view is null || await access.GetAsync(view.ProjectId, ct) is not { } a || (!view.Shared && view.OwnerUserId != me.UserId))
        {
            return PermissionFilters.NotFound();
        }

        if (view.OwnerUserId != me.UserId && !a.Can(Permissions.ProjectSettingsEdit))
        {
            return Results.Problem(statusCode: 403, title: "Only its owner or a project manager can delete this view.");
        }

        db.SavedViews.Remove(view);
        await db.SaveChangesAsync(ct);
        return Results.NoContent();
    }

    /// <summary>
    /// GET /api/views/{id}/tickets: the view's tickets, filtered on the server. A view the user can't open (another org, a project they can't see,
    /// someone else's private view, or no such view) answers the same 404 with no body data, so a link leaks neither tickets nor counts
    /// (the page then shows an empty list).
    /// </summary>
    private static async Task<IResult> Tickets(Guid id, TicketsDbContext db, ICurrentUser me, IProjectAccess access, CancellationToken ct)
    {
        if (!me.IsAuthenticated)
        {
            return Results.Problem(statusCode: 401, title: "Sign in first.");
        }

        var view = await db.SavedViews.AsNoTracking().FirstOrDefaultAsync(v => v.Id == id, ct);
        if (view is null || (!view.Shared && view.OwnerUserId != me.UserId) || await access.GetAsync(view.ProjectId, ct) is not { } a)
        {
            return PermissionFilters.NotFound();
        }

        var rows = await FilteredAsync(view.ProjectId, view.Query, db, me.UserId, ct);
        return Results.Ok(new
        {
            view = new { view.Id, view.Name, view.Kind, view.Query, view.Shared, view.ProjectId },
            total = rows.Count,
            tickets = rows.Select(t => new { t.Id, Key = $"{a.Key}-{t.Number}", t.Title, t.StatusId, t.AssigneeUserId, t.DueDate }),
        });
    }

    /// <summary>GET …/tickets/export.csv?{filter}: the current filter as CSV, only this project's tickets (permission-checked route).</summary>
    private static async Task<IResult> Export(Guid projectId, HttpContext http, TicketsDbContext db, IProjectsApi projects, ICurrentUser me, CancellationToken ct)
    {
        var key = http.ProjectAccess().Key;
        var rows = await FilteredAsync(projectId, http.Request.QueryString.Value, db, me.UserId, ct);
        var statuses = (await projects.GetStatusesAsync(projectId, ct)).ToDictionary(s => s.Id, s => s.Name);
        var people = (await projects.GetPeopleAsync(projectId, ct)).ToDictionary(p => p.UserId, p => p.Name);
        var csv = new StringBuilder("Key,Title,Type,Status,Assignee,Priority,Points,Start,Due,Labels\r\n");
        foreach (var t in rows)
        {
            string[] cells = [$"{key}-{t.Number}", t.Title, t.Type.ToString(), statuses.GetValueOrDefault(t.StatusId) ?? "", t.AssigneeUserId is { } u ? people.GetValueOrDefault(u) ?? "Former member" : "",
                t.Priority.ToString(), t.Points?.ToString(System.Globalization.CultureInfo.InvariantCulture) ?? "", t.StartDate?.ToString("yyyy-MM-dd") ?? "", t.DueDate?.ToString("yyyy-MM-dd") ?? "", string.Join("; ", t.Labels)];
            csv.Append(string.Join(',', cells.Select(Cell))).Append("\r\n");
        }

        return Results.File(Encoding.UTF8.GetPreamble().Concat(Encoding.UTF8.GetBytes(csv.ToString())).ToArray(), "text/csv; charset=utf-8", $"{key}-tickets.csv");
    }

    /// <summary>A CSV cell: quoted, and a leading = + - @ is defused so a spreadsheet never runs it as a formula.</summary>
    /// <param name="value">The value.</param>
    public static string Cell(string value)
    {
        var v = value.Length > 0 && "=+-@\t\r".Contains(value[0]) ? "'" + value : value;
        return "\"" + v.Replace("\"", "\"\"") + "\"";
    }

    private static async Task<List<Ticket>> FilteredAsync(Guid projectId, string? query, TicketsDbContext db, Guid me, CancellationToken ct)
    {
        var filter = TicketFilter.Parse(query);
        var active = await db.Sprints.Where(s => s.ProjectId == projectId && s.Status == SprintStatus.Active).Select(s => (Guid?)s.Id).FirstOrDefaultAsync(ct);
        var rows = await filter.Apply(db.Tickets.AsNoTracking().Where(t => t.ProjectId == projectId), db, me, active)
            .OrderByDescending(t => t.Number).Take(5000).ToListAsync(ct);
        return [.. rows.Where(t => filter.MatchesField(t.Fields))];
    }
}
