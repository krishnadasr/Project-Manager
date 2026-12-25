using System.Text;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Orgs.Application;
using Platform;
using Projects.Application;
using Projects.Domain;
using Tickets.Application;
using Tickets.Domain;
using Tickets.Infrastructure;

namespace Tickets.Endpoints;

/// <summary>Saves a view or filter (FR-5.4).</summary>
/// <param name="Name">Name, 1–80 characters.</param>
/// <param name="Kind">board, list, table, calendar, timeline or filter.</param>
/// <param name="Query">Filter, columns and swimlanes as the page's URL query.</param>
/// <param name="Shared">Shared with everyone in its projects.</param>
/// <param name="ProjectIds">Every project it covers; none = the project in the address.</param>
/// <param name="People">Shared with these people.</param>
public sealed record SaveViewRequest(string? Name, string? Kind, string? Query, bool Shared, Guid[]? ProjectIds = null, Guid[]? People = null);

/// <summary>
/// Saved views and filters, and the filtered ticket reads behind them (FR-5.4). The filter runs on the server, inside the projects the user can
/// open, so a link never shows (or counts) tickets the user can't see.
/// Who sees a view: its owner, everyone in its projects when it is shared, or the people it is shared with; each of them also needs access
/// to at least one of its projects. Everyone else gets the same 404 as for a view that doesn't exist.
/// </summary>
public static class ViewEndpoints
{
    /// <summary>Longest saved query.</summary>
    internal const int MaxQuery = 2000;
    /// <summary>Most projects in one filter.</summary>
    private const int MaxProjects = 20;
    /// <summary>Most tickets sent to the filter page; the total still counts the rest.</summary>
    private const int MaxRows = 500;

    private static readonly HashSet<string> Kinds = ["board", "list", "table", "calendar", "timeline", "filter"];

    /// <summary>Maps the routes.</summary>
    /// <param name="app">The route builder.</param>
    public static void MapViewEndpoints(this IEndpointRouteBuilder app)
    {
        var p = app.MapGroup("/api/projects/{projectId:guid}");
        p.MapGet("/views", List).RequireProjectPermission(Permissions.ProjectView);
        p.MapPost("/views", Save).RequireProjectPermission(Permissions.ProjectView);
        p.MapGet("/tickets/export.csv", Export).RequireProjectPermission(Permissions.ProjectView);
        var views = app.MapGroup("/api/views");
        views.AddEndpointFilter(async (c, next) =>
            c.HttpContext.RequestServices.GetRequiredService<ICurrentUser>().IsAuthenticated ? await next(c) : Results.Problem(statusCode: 401, title: "Sign in first."));
        views.MapGet("/", Mine);
        views.MapGet("/preview", Preview);
        views.MapGet("/options", Options);
        views.MapGet("/people", People);
        views.MapPut("/{id:guid}", Update);
        views.MapDelete("/{id:guid}", Delete);
        views.MapGet("/{id:guid}/tickets", Tickets);
    }

    /// <summary>GET …/views: the project's views I can see.</summary>
    private static async Task<IResult> List(Guid projectId, TicketsDbContext db, ICurrentUser me, CancellationToken ct)
    {
        var userId = me.UserId;
        return Results.Ok(await db.SavedViews.Where(v => (v.ProjectId == projectId || v.AlsoProjectIds.Contains(projectId)) && (v.Shared || v.OwnerUserId == userId || v.SharedWith.Contains(userId)))
            .OrderBy(v => v.Name).Select(v => new { v.Id, v.Name, v.Kind, v.Query, Shared = v.Shared || v.SharedWith.Count > 0, Mine = v.OwnerUserId == userId }).ToListAsync(ct));
    }

    /// <summary>GET /api/views: every view and filter I can see in my live projects.</summary>
    private static async Task<IResult> Mine(TicketsDbContext db, IProjectsApi projects, IOrgsApi orgs, ICurrentUser me, CancellationToken ct)
    {
        var userId = me.UserId;
        var open = await projects.GetVisibleProjectsAsync(ct);
        var ids = open.Select(p => p.Id).ToList();
        var views = await db.SavedViews.AsNoTracking()
            .Where(v => (v.Shared || v.OwnerUserId == userId || v.SharedWith.Contains(userId)) && (ids.Contains(v.ProjectId) || v.AlsoProjectIds.Any(id => ids.Contains(id))))
            .OrderBy(v => v.Name).ToListAsync(ct);
        var owners = await OwnersAsync(views, orgs, ct);
        return Results.Ok(views.Select(v => Shown(v, open.Where(p => v.ProjectId == p.Id || v.AlsoProjectIds.Contains(p.Id)), owners, userId)));
    }

    /// <summary>POST …/views: saves the current view. Anyone who can open the project saves private views; sharing needs ticket.create.</summary>
    private static async Task<IResult> Save(Guid projectId, SaveViewRequest req, TicketsDbContext db, IProjectAccess access, IProjectsApi projects, ICurrentUser me, CancellationToken ct)
    {
        var view = new SavedView { ProjectId = projectId, OwnerUserId = me.UserId, Name = "", Kind = "", Query = "" };
        if (await ApplyAsync(view, req with { ProjectIds = [projectId, .. req.ProjectIds ?? []] }, access, projects, me, ct) is { } error)
        {
            return error;
        }

        db.SavedViews.Add(view);
        await db.SaveChangesAsync(ct);
        return Results.Ok(new { view.Id, view.Name, view.Kind, view.Query, Shared = view.Shared || view.SharedWith.Count > 0, Mine = true });
    }

    /// <summary>PUT /api/views/{id}: the owner changes the filter, its name or who sees it.</summary>
    private static async Task<IResult> Update(Guid id, SaveViewRequest req, TicketsDbContext db, IProjectAccess access, IProjectsApi projects, ICurrentUser me, CancellationToken ct)
    {
        if (await FindAsync(id, db, access, projects, me, ct) is not var (view, _))
        {
            return PermissionFilters.NotFound();
        }

        if (view.OwnerUserId != me.UserId)
        {
            return Results.Problem(statusCode: 403, title: "Only its owner can change this filter. Save your own copy instead.");
        }

        if (await ApplyAsync(view, req, access, projects, me, ct) is { } error)
        {
            return error;
        }

        await db.SaveChangesAsync(ct);
        return Results.NoContent();
    }

    /// <summary>Checks the request and copies it to the view; an error result when refused.</summary>
    private static async Task<IResult?> ApplyAsync(SavedView view, SaveViewRequest req, IProjectAccess access, IProjectsApi projects, ICurrentUser me, CancellationToken ct)
    {
        var name = req.Name?.Trim() ?? "";
        if (name.Length is 0 or > 80 || !Kinds.Contains(req.Kind ?? ""))
        {
            return TicketEndpoints.Invalid("name", "Give the view a name (up to 80 characters).");
        }

        if (req.Query?.Length > MaxQuery)
        {
            return TicketEndpoints.Invalid("query", "This filter has too many choices. Take some out.");
        }

        List<Guid> ids = [.. (req.ProjectIds ?? []).Distinct()];
        var open = ids.Count is 0 or > MaxProjects ? [] : await OpenAsync(ids, access, projects, ct);
        if (open.Count == 0 || open.Count < ids.Count)
        {
            return TicketEndpoints.Invalid("projectIds", $"Pick 1 to {MaxProjects} projects you can open.");
        }

        List<Guid> people = [];
        if (req.Shared || req.People is { Length: > 0 })
        {
            if (open.Any(p => !p.Permissions.Contains(Permissions.TicketCreate)))
            {
                return Results.Problem(statusCode: 403, title: "Only project members who can create tickets share views.");
            }

            // Sharing with the projects already includes everyone who could be picked.
            people = req.Shared ? [] : [.. (await projects.GetViewersAsync(ids, ct)).Select(m => m.UserId).Where(u => u != me.UserId && req.People!.Contains(u))];
            if (!req.Shared && people.Count == 0)
            {
                return TicketEndpoints.Invalid("people", "Pick at least one person who can open one of these projects.");
            }
        }

        // The page can't show projects the owner lost access to, so a save must not drop them.
        foreach (var old in view.AlsoProjectIds.Prepend(view.ProjectId).Except(ids).ToList())
        {
            if (await access.GetAsync(old, ct) is null)
            {
                ids.Add(old);
            }
        }

        (view.Name, view.Kind, view.Query, view.Shared, view.SharedWith) = (name, req.Kind!, (req.Query ?? "").TrimStart('?'), req.Shared, people);
        (view.ProjectId, view.AlsoProjectIds) = (ids[0], ids[1..]);
        return null;
    }

    /// <summary>DELETE /api/views/{id}: the owner, or a manager of its first project for a shared view.</summary>
    private static async Task<IResult> Delete(Guid id, TicketsDbContext db, ICurrentUser me, IProjectAccess access, IProjectsApi projects, CancellationToken ct)
    {
        if (await FindAsync(id, db, access, projects, me, ct) is not var (view, open))
        {
            return PermissionFilters.NotFound();
        }

        if (view.OwnerUserId != me.UserId && !open.Any(p => p.Id == view.ProjectId && p.Permissions.Contains(Permissions.ProjectSettingsEdit)))
        {
            return Results.Problem(statusCode: 403, title: "Only its owner or a project manager can delete this view.");
        }

        db.SavedViews.Remove(view);
        await db.SaveChangesAsync(ct);
        return Results.NoContent();
    }

    /// <summary>
    /// GET /api/views/{id}/tickets: the view and its tickets, filtered on the server. A view the user can't open (another org, projects they can't see,
    /// not shared with them, or no such view) answers the same 404 with no body data, so a link leaks neither tickets nor counts.
    /// </summary>
    private static async Task<IResult> Tickets(Guid id, TicketsDbContext db, ICurrentUser me, IProjectAccess access, IProjectsApi projects, IOrgsApi orgs, CancellationToken ct)
    {
        if (await FindAsync(id, db, access, projects, me, ct) is not var (view, open))
        {
            return PermissionFilters.NotFound();
        }

        return Results.Ok(await ResultAsync(open, view.Query, Shown(view, open, await OwnersAsync([view], orgs, ct), me.UserId), db, projects, me, ct));
    }

    /// <summary>GET /api/views/preview?project=&amp;{filter}: tickets of an unsaved filter; projects the user can't open are left out.</summary>
    private static async Task<IResult> Preview(HttpContext http, TicketsDbContext db, IProjectAccess access, IProjectsApi projects, ICurrentUser me, CancellationToken ct) =>
        Results.Ok(await ResultAsync(await OpenAsync(ProjectIds(http), access, projects, ct), http.Request.QueryString.Value, null, db, projects, me, ct));

    /// <summary>GET /api/views/options?project=: what a filter over these projects can pick from; projects the user can't open are left out.</summary>
    private static async Task<IResult> Options(HttpContext http, TicketsDbContext db, IProjectAccess access, IProjectsApi projects, CancellationToken ct)
    {
        var open = await OpenAsync(ProjectIds(http), access, projects, ct);
        var ids = open.Select(p => p.Id).ToList();
        var people = new Dictionary<Guid, string>();
        var fields = new List<CustomFieldInfo>();
        foreach (var id in ids)
        {
            foreach (var person in await projects.GetPeopleAsync(id, ct))
            {
                people[person.UserId] = person.Name;
            }

            fields.AddRange(await projects.GetCustomFieldsAsync(id, ct));
        }

        var labels = await db.Labels.Where(l => ids.Contains(l.ProjectId)).Select(l => l.Name).ToListAsync(ct);
        labels.AddRange(await db.Tickets.Where(t => ids.Contains(t.ProjectId)).SelectMany(t => t.Labels).Distinct().ToListAsync(ct));
        return Results.Ok(new
        {
            projects = open.Select(p => new { p.Id, p.Key, p.Name, CanShare = p.Permissions.Contains(Permissions.TicketCreate) }),
            statuses = open.SelectMany(p => p.Statuses).Select(s => new { s.Id, s.Name, s.Category }),
            people = people.OrderBy(p => p.Value, StringComparer.CurrentCultureIgnoreCase).Select(p => new { UserId = p.Key, Name = p.Value }),
            labels = labels.Distinct().Order(StringComparer.OrdinalIgnoreCase),
            sprints = await db.Sprints.Where(s => ids.Contains(s.ProjectId)).OrderByDescending(s => s.Number).Select(s => new { s.Id, s.Name, s.Status }).ToListAsync(ct),
            milestones = await db.Milestones.Where(m => ids.Contains(m.ProjectId)).OrderBy(m => m.Name).Select(m => new { m.Id, m.Name }).ToListAsync(ct),
            fields,
        });
    }

    /// <summary>GET /api/views/people?project=: who a filter over these projects can be shared with. Guests, who can't see the member list, get project members only.</summary>
    private static async Task<IResult> People(HttpContext http, IProjectAccess access, IProjectsApi projects, ICurrentUser me, CancellationToken ct)
    {
        var ids = (await OpenAsync(ProjectIds(http), access, projects, ct)).Select(p => p.Id).ToList();
        var people = await projects.GetViewersAsync(ids, ct);
        if (!Permissions.OrgHas(await me.GetOrgRoleAsync(ct), Permissions.OrgMembersView))
        {
            var members = new HashSet<Guid>();
            foreach (var id in ids)
            {
                members.UnionWith((await projects.GetPeopleAsync(id, ct)).Select(p => p.UserId));
            }

            people = [.. people.Where(p => members.Contains(p.UserId))];
        }

        return Results.Ok(people.Where(p => p.UserId != me.UserId).OrderBy(p => p.Name, StringComparer.CurrentCultureIgnoreCase).Select(p => new { p.UserId, p.Name }));
    }

    /// <summary>The view with the projects of it the user can open; null when the user may not see it.</summary>
    private static async Task<(SavedView View, IReadOnlyList<VisibleProject> Open)?> FindAsync(Guid id, TicketsDbContext db, IProjectAccess access, IProjectsApi projects, ICurrentUser me, CancellationToken ct)
    {
        var view = await db.SavedViews.FirstOrDefaultAsync(v => v.Id == id, ct);
        if (view is null || !(view.Shared || view.OwnerUserId == me.UserId || view.SharedWith.Contains(me.UserId)))
        {
            return null;
        }

        var open = await OpenAsync([view.ProjectId, .. view.AlsoProjectIds], access, projects, ct);
        return open.Count == 0 ? null : (view, open);
    }

    /// <summary>Those of the projects that the user can open, archived ones included.</summary>
    private static async Task<IReadOnlyList<VisibleProject>> OpenAsync(IReadOnlyCollection<Guid> ids, IProjectAccess access, IProjectsApi projects, CancellationToken ct)
    {
        var open = (await projects.GetVisibleProjectsAsync(ct)).Where(p => ids.Contains(p.Id)).ToList();
        foreach (var id in ids.Except(open.Select(p => p.Id)).ToList())
        {
            if (await access.GetAsync(id, ct) is { } a)
            {
                open.Add(new VisibleProject(a.ProjectId, a.Key, a.Name, a.Role, a.Permissions, await projects.GetStatusesAsync(id, ct)));
            }
        }

        return open;
    }

    /// <summary>The "project" keys of the query.</summary>
    private static List<Guid> ProjectIds(HttpContext http) =>
        [.. http.Request.Query["project"].Select(p => Guid.TryParse(p, out var id) ? id : Guid.Empty).Where(id => id != Guid.Empty).Distinct().Take(100)];

    /// <summary>Owner id → name.</summary>
    private static async Task<Dictionary<Guid, string>> OwnersAsync(IEnumerable<SavedView> views, IOrgsApi orgs, CancellationToken ct)
    {
        var names = new Dictionary<Guid, string>();
        foreach (var id in views.Select(v => v.OwnerUserId).Distinct())
        {
            names[id] = (await orgs.GetMemberAsync(id, ct))?.Name ?? "Former member";
        }

        return names;
    }

    /// <summary>The view as the page shows it: only projects the user can open; the list of people only for its owner.</summary>
    private static object Shown(SavedView v, IEnumerable<VisibleProject> open, Dictionary<Guid, string> owners, Guid me) => new
    {
        v.Id, v.Name, v.Kind, v.Query, v.Shared, Mine = v.OwnerUserId == me, Owner = owners[v.OwnerUserId],
        People = v.OwnerUserId == me ? v.SharedWith : null,
        Projects = open.Select(p => new { p.Id, p.Key, p.Name }),
    };

    /// <summary>The filter's tickets with names, last changed first.</summary>
    private static async Task<object> ResultAsync(IReadOnlyList<VisibleProject> open, string? query, object? view, TicketsDbContext db, IProjectsApi projects, ICurrentUser me, CancellationToken ct)
    {
        var keys = open.ToDictionary(p => p.Id, p => p.Key);
        var statuses = open.SelectMany(p => p.Statuses).ToDictionary(s => s.Id);
        var rows = await FilteredAsync(keys.Keys, statuses.Values, query, db, me.UserId, ct);
        var names = new Dictionary<Guid, string>();
        foreach (var id in keys.Keys)
        {
            foreach (var person in await projects.GetPeopleAsync(id, ct))
            {
                names[person.UserId] = person.Name;
            }
        }

        return new
        {
            view,
            total = rows.Count,
            categories = rows.GroupBy(t => statuses.GetValueOrDefault(t.StatusId)?.Category ?? StatusCategory.ToDo).Select(g => new { Category = g.Key, Count = g.Count() }),
            tickets = rows.OrderByDescending(t => t.UpdatedAt).Take(MaxRows).Select(t => new
            {
                t.Id, Key = $"{keys[t.ProjectId]}-{t.Number}", t.Title, t.Type, t.StatusId, Status = statuses.GetValueOrDefault(t.StatusId)?.Name, statuses.GetValueOrDefault(t.StatusId)?.Category,
                t.AssigneeUserId, Assignee = t.AssigneeUserId is { } u ? names.GetValueOrDefault(u) ?? "Former member" : null, t.Priority, t.Labels, t.DueDate, Blocked = t.BlockedReason != null,
            }),
        };
    }

    /// <summary>GET …/tickets/export.csv?{filter}: the current filter as CSV, only this project's tickets (permission-checked route).</summary>
    private static async Task<IResult> Export(Guid projectId, HttpContext http, TicketsDbContext db, IProjectsApi projects, ICurrentUser me, IAuditLog audit, CancellationToken ct)
    {
        var key = http.ProjectAccess().Key;
        var workflow = await projects.GetStatusesAsync(projectId, ct);
        var rows = await FilteredAsync([projectId], workflow, http.Request.QueryString.Value, db, me.UserId, ct);
        var statuses = workflow.ToDictionary(s => s.Id, s => s.Name);
        var people = (await projects.GetPeopleAsync(projectId, ct)).ToDictionary(p => p.UserId, p => p.Name);
        var csv = new StringBuilder("Key,Title,Type,Status,Assignee,Priority,Points,Start,Due,Labels\r\n");
        foreach (var t in rows)
        {
            string[] cells = [$"{key}-{t.Number}", t.Title, t.Type.ToString(), statuses.GetValueOrDefault(t.StatusId) ?? "", t.AssigneeUserId is { } u ? people.GetValueOrDefault(u) ?? "Former member" : "",
                t.Priority.ToString(), t.Points?.ToString(System.Globalization.CultureInfo.InvariantCulture) ?? "", t.StartDate?.ToString("yyyy-MM-dd") ?? "", t.DueDate?.ToString("yyyy-MM-dd") ?? "", string.Join("; ", t.Labels)];
            csv.Append(string.Join(',', cells.Select(Csv.Cell))).Append("\r\n");
        }

        await audit.WriteAsync(AuditActions.Exported, http.ProjectAccess().Name, $"{rows.Count} tickets as CSV", ct: ct);
        return Results.File(Encoding.UTF8.GetPreamble().Concat(Encoding.UTF8.GetBytes(csv.ToString())).ToArray(), "text/csv; charset=utf-8", $"{key}-tickets.csv");
    }

    private static async Task<List<Ticket>> FilteredAsync(IReadOnlyCollection<Guid> projectIds, IEnumerable<StatusInfo> statuses, string? query, TicketsDbContext db, Guid me, CancellationToken ct)
    {
        var filter = TicketFilter.Parse(query);
        var active = await db.Sprints.Where(s => projectIds.Contains(s.ProjectId) && s.Status == SprintStatus.Active).ToDictionaryAsync(s => s.ProjectId, s => s.Id, ct);
        var rows = await filter.Apply(db.Tickets.AsNoTracking().Where(t => projectIds.Contains(t.ProjectId)), db, me, active, statuses.ToDictionary(s => s.Id, s => s.Category))
            .OrderByDescending(t => t.Number).Take(5000).ToListAsync(ct);
        return [.. rows.Where(t => filter.MatchesField(t.Fields))];
    }
}
