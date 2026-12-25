using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.Extensions;
using Microsoft.AspNetCore.Routing;
using Microsoft.AspNetCore.WebUtilities;
using Microsoft.EntityFrameworkCore;
using Platform;
using Tickets.Domain;
using Tickets.Infrastructure;

namespace Tickets.Endpoints;

/// <summary>Adds or renames a label.</summary>
/// <param name="Name">The label.</param>
/// <param name="To">Rename: its new name. An existing name merges the two.</param>
public sealed record LabelRequest(string? Name, string? To = null);

/// <summary>Labels tab: the labels a project offers on its tickets. Renaming or deleting one changes the tickets and saved filters that use it.</summary>
public static class LabelEndpoints
{
    /// <summary>Maps /api/projects/{projectId}/labels.</summary>
    /// <param name="app">The route builder.</param>
    public static void MapLabelEndpoints(this IEndpointRouteBuilder app)
    {
        var labels = app.MapGroup("/api/projects/{projectId:guid}/labels");
        labels.MapGet("/", List).RequireProjectPermission(Permissions.ProjectView);
        labels.MapPost("/", Add).RequireProjectPermission(Permissions.ProjectSettingsEdit);
        labels.MapPut("/", Rename).RequireProjectPermission(Permissions.ProjectSettingsEdit);
        labels.MapDelete("/", Delete).RequireProjectPermission(Permissions.ProjectSettingsEdit);
    }

    /// <summary>GET: every label of the project with the number of tickets that use it.</summary>
    private static async Task<IResult> List(Guid projectId, TicketsDbContext db, CancellationToken ct) =>
        Results.Ok((await CountsAsync(projectId, db, ct)).Select(l => new { Name = l.Key, Tickets = l.Value }));

    /// <summary>POST: offers a new label.</summary>
    private static async Task<IResult> Add(Guid projectId, LabelRequest req, TicketsDbContext db, CancellationToken ct)
    {
        if (Clean(req.Name) is not { } name)
        {
            return BadName("name");
        }

        if ((await CountsAsync(projectId, db, ct)).ContainsKey(name))
        {
            return TicketEndpoints.Invalid("name", $"“{name}” is already a label.");
        }

        await OfferAsync(projectId, name, db, ct);
        return Results.NoContent();
    }

    /// <summary>PUT: renames a label everywhere.</summary>
    private static async Task<IResult> Rename(Guid projectId, LabelRequest req, TicketsDbContext db, ICurrentUser me, CancellationToken ct) =>
        Clean(req.To) is { } to ? await ReplaceAsync(projectId, Normal(req.Name), to, db, me, ct) : BadName("to");

    /// <summary>DELETE ?name=&amp;replaceWith=: takes a label off the list and off its tickets, or gives those tickets another label instead.</summary>
    private static async Task<IResult> Delete(Guid projectId, string? name, string? replaceWith, TicketsDbContext db, ICurrentUser me, CancellationToken ct)
    {
        var to = Clean(replaceWith);
        return string.IsNullOrWhiteSpace(replaceWith) || to is not null ? await ReplaceAsync(projectId, Normal(name), to, db, me, ct) : BadName("replaceWith");
    }

    /// <summary>Swaps (or, without a new name, removes) a label on the list, on every ticket and in saved filters, in one transaction. The old labels stay in each ticket's history.</summary>
    private static async Task<IResult> ReplaceAsync(Guid projectId, string from, string? to, TicketsDbContext db, ICurrentUser me, CancellationToken ct)
    {
        if (!(await CountsAsync(projectId, db, ct)).ContainsKey(from))
        {
            return PermissionFilters.NotFound();
        }

        if (from == to)
        {
            return Results.NoContent();
        }

        await using var tx = await db.Database.BeginTransactionAsync(ct);
        var now = DateTimeOffset.UtcNow;
        foreach (var t in await db.Tickets.Where(t => t.ProjectId == projectId && t.Labels.Contains(from)).Select(t => new { t.Id, t.Labels }).ToListAsync(ct))
        {
            var labels = t.Labels.Select(l => l == from ? to : l).OfType<string>().Distinct();
            // History only, no TicketChanged event: a label rename must not notify the watchers of every ticket.
            db.Activity.Add(new TicketActivity
            {
                Id = Guid.CreateVersion7(), TicketId = t.Id, ActorName = me.Name, ActorUserId = me.UserId, Kind = "Changed", At = now,
                Changes = [new FieldChange("Labels", string.Join(", ", t.Labels), string.Join(", ", labels))],
            });
        }

        var orgId = db.CurrentOrgId;
        if (to is null)
        {
            await db.Database.ExecuteSqlAsync($"UPDATE tickets.tickets SET labels = array_remove(labels, {from}) WHERE org_id = {orgId} AND project_id = {projectId} AND {from} = ANY(labels)", ct);
        }
        else
        {
            await db.Database.ExecuteSqlAsync(
                $"UPDATE tickets.tickets SET labels = CASE WHEN {to} = ANY(labels) THEN array_remove(labels, {from}) ELSE array_replace(labels, {from}, {to}) END WHERE org_id = {orgId} AND project_id = {projectId} AND {from} = ANY(labels)", ct);
            await OfferAsync(projectId, to, db, ct);
            foreach (var view in await db.SavedViews.Where(v => v.ProjectId == projectId || v.AlsoProjectIds.Contains(projectId)).ToListAsync(ct))
            {
                view.Query = RenameInQuery(view.Query, from, to, keepOld: view.AlsoProjectIds.Count > 0);
            }
        }

        await db.Labels.Where(l => l.ProjectId == projectId && l.Name == from).ExecuteDeleteAsync(ct);
        await db.SaveChangesAsync(ct);
        await tx.CommitAsync(ct);
        return Results.NoContent();
    }

    /// <summary>A filter on the old label follows the rename. Over several projects it keeps the old label too: the others may still use it.</summary>
    /// <param name="query">The saved URL query.</param>
    /// <param name="from">Old label.</param>
    /// <param name="to">New label.</param>
    /// <param name="keepOld">Match both.</param>
    private static string RenameInQuery(string query, string from, string to, bool keepOld)
    {
        var parts = QueryHelpers.ParseQuery(query).SelectMany(p => p.Value.Select(v => (p.Key, Value: v ?? ""))).ToList();
        if (!parts.Contains(("label", from)))
        {
            return query;
        }

        var next = new QueryBuilder(parts.SelectMany(p => p != ("label", from) ? [p] : keepOld ? [p, ("label", to)] : new[] { ("label", to) }).Distinct()
            .Select(p => KeyValuePair.Create(p.Item1, p.Item2))).ToString().TrimStart('?');
        return next.Length <= ViewEndpoints.MaxQuery ? next : query;
    }

    /// <summary>Label → tickets using it: the offered labels and every label in use, by name.</summary>
    private static async Task<SortedDictionary<string, int>> CountsAsync(Guid projectId, TicketsDbContext db, CancellationToken ct)
    {
        var used = await db.Tickets.Where(t => t.ProjectId == projectId).SelectMany(t => t.Labels).GroupBy(l => l).Select(g => new { g.Key, Count = g.Count() }).ToListAsync(ct);
        var all = new SortedDictionary<string, int>(used.ToDictionary(u => u.Key, u => u.Count), StringComparer.OrdinalIgnoreCase);
        foreach (var name in await db.Labels.Where(l => l.ProjectId == projectId).Select(l => l.Name).ToListAsync(ct))
        {
            all.TryAdd(name, 0);
        }

        return all;
    }

    /// <summary>Adds a label to the list unless it is there (also when two people add it at once).</summary>
    private static Task OfferAsync(Guid projectId, string name, TicketsDbContext db, CancellationToken ct)
    {
        var orgId = db.CurrentOrgId;
        return db.Database.ExecuteSqlAsync($"INSERT INTO tickets.labels (project_id, name, org_id) VALUES ({projectId}, {name}, {orgId}) ON CONFLICT DO NOTHING", ct);
    }

    private static string Normal(string? name) => (name ?? "").Trim().ToLowerInvariant();

    /// <summary>The label as stored, or null when it is empty, too long, or has a separator that lists of labels are split by.</summary>
    private static string? Clean(string? name) => Normal(name) is { Length: > 0 and <= 40 } n && n.IndexOfAny([',', ';']) < 0 ? n : null;

    private static IResult BadName(string field) => TicketEndpoints.Invalid(field, "Give the label a name: up to 40 characters, without commas.");
}
