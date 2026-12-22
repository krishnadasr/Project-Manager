using System.Text.Json.Nodes;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Routing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using Platform;
using Projects.Application;
using Tickets.Application;
using Tickets.Domain;
using Tickets.Infrastructure;
using JsonOptions = Microsoft.AspNetCore.Http.Json.JsonOptions;

namespace Tickets.Endpoints;

/// <summary>New link from this ticket to another, by key.</summary>
/// <param name="Type">How this ticket relates to the other.</param>
/// <param name="Key">The other ticket's key, e.g. "PAY-12".</param>
/// <param name="CloseDuplicate">With Duplicates: also move this ticket (the duplicate) to Done.</param>
public sealed record LinkRequest(LinkType? Type, string? Key, bool CloseDuplicate = false);

/// <summary>Checklist item fields; null leaves a field as it is.</summary>
/// <param name="Text">What to do.</param>
/// <param name="Done">Ticked.</param>
/// <param name="Rank">New order.</param>
public sealed record ChecklistRequest(string? Text, bool? Done, double? Rank);

/// <summary>Add someone as a watcher or reviewer.</summary>
/// <param name="UserId">The project member.</param>
/// <param name="Reviewer">Asked to review.</param>
public sealed record WatcherRequest(Guid? UserId, bool Reviewer = false);

/// <summary>Bulk edit from the List view.</summary>
/// <param name="Ids">Tickets to change (at most 200).</param>
/// <param name="Changes">Fields to set: statusId, assigneeUserId, priority, labels, sprintId, milestoneId.</param>
public sealed record BulkRequest(Guid[]? Ids, JsonObject? Changes);

/// <summary>Clone options.</summary>
/// <param name="SubTasks">Also copy the sub-tasks.</param>
/// <param name="Attachments">Also link the same attachment files.</param>
public sealed record CloneRequest(bool SubTasks = false, bool Attachments = false);

/// <summary>Move to another project.</summary>
/// <param name="ProjectId">The target project.</param>
public sealed record MoveRequest(Guid? ProjectId);

/// <summary>FR-4.3 to 4.6: links, checklists, watchers, bulk edit, clone and move. Every action checks the ticket's project permission first.</summary>
public static class TicketWorkEndpoints
{
    /// <summary>Most tickets in one bulk edit.</summary>
    private const int BulkMax = 200;

    /// <summary>Fields bulk edit may set.</summary>
    private static readonly HashSet<string> BulkFields = ["statusId", "assigneeUserId", "priority", "labels", "sprintId", "milestoneId"];

    /// <summary>Maps the routes under /api/tickets.</summary>
    /// <param name="app">The route builder.</param>
    public static void MapTicketWorkEndpoints(this IEndpointRouteBuilder app)
    {
        var t = app.MapGroup("/api/tickets");
        t.MapPost("/bulk", Bulk);
        t.MapPost("/{id:guid}/links", AddLink);
        t.MapDelete("/{id:guid}/links/{linkId:guid}", RemoveLink);
        t.MapPost("/{id:guid}/checklist", AddItem);
        t.MapPatch("/{id:guid}/checklist/{itemId:guid}", EditItem);
        t.MapDelete("/{id:guid}/checklist/{itemId:guid}", RemoveItem);
        t.MapPost("/{id:guid}/watch", (Guid id, TicketsDbContext db, IProjectAccess a, ICurrentUser me, CancellationToken ct) => Watch(id, true, db, a, me, ct));
        t.MapDelete("/{id:guid}/watch", (Guid id, TicketsDbContext db, IProjectAccess a, ICurrentUser me, CancellationToken ct) => Watch(id, false, db, a, me, ct));
        t.MapPost("/{id:guid}/watchers", AddWatcher);
        t.MapDelete("/{id:guid}/watchers/{userId:guid}", RemoveWatcher);
        t.MapPost("/{id:guid}/clone", Clone);
        t.MapPost("/{id:guid}/move", Move);
    }

    /// <summary>The ticket and the caller's access, or the error to return (401, 404, 403/archived), checked before anything is read from the body.</summary>
    /// <param name="id">The ticket.</param>
    /// <param name="permission">Project permission needed.</param>
    /// <param name="db">The module database.</param>
    /// <param name="accessor">Checks the user's access to a project.</param>
    /// <param name="me">The signed-in user.</param>
    /// <param name="ct">Cancels the request.</param>
    private static async Task<(Ticket Ticket, ProjectAccess Access, IResult? Error)> LoadAsync(
        Guid id, string permission, TicketsDbContext db, IProjectAccess accessor, ICurrentUser me, CancellationToken ct)
    {
        if (!me.IsAuthenticated)
        {
            return (null!, null!, Results.Problem(statusCode: 401, title: "Sign in first."));
        }

        var t = await db.Tickets.FirstOrDefaultAsync(x => x.Id == id, ct);
        var access = t is null ? null : await accessor.GetAsync(t.ProjectId, ct);
        if (t is null || access is null)
        {
            return (null!, null!, PermissionFilters.NotFound());
        }

        return access.Can(permission) ? (t, access, null) : (t, access, access.IsArchived ? PermissionFilters.Archived() : PermissionFilters.Forbidden());
    }

    /// <summary>The ticket's links to tickets the caller can see, with their keys.</summary>
    /// <param name="ticketId">The ticket.</param>
    /// <param name="db">The module database.</param>
    /// <param name="accessor">Checks the user's access to a project.</param>
    /// <param name="ct">Cancels the request.</param>
    internal static async Task<List<object>> LinksAsync(Guid ticketId, TicketsDbContext db, IProjectAccess accessor, CancellationToken ct)
    {
        var rows = await (from l in db.Links
                          join o in db.Tickets on l.OtherTicketId equals o.Id
                          where l.TicketId == ticketId
                          orderby l.CreatedAt
                          select new { l.Id, l.Type, Other = new { o.Id, o.ProjectId, o.Number, o.Title } }).ToListAsync(ct);
        var result = new List<object>();
        foreach (var r in rows)
        {
            if (await accessor.GetAsync(r.Other.ProjectId, ct) is { } p)
            {
                result.Add(new { r.Id, r.Type, Ticket = new { r.Other.Id, Key = $"{p.Key}-{r.Other.Number}", r.Other.Title } });
            }
        }

        return result;
    }

    /// <summary>POST …/links: links this ticket to another one; the reverse side is added too. "Duplicates" can close this ticket.</summary>
    /// <param name="id">The ticket.</param>
    /// <param name="req">Link type and the other ticket's key.</param>
    /// <param name="db">The module database.</param>
    /// <param name="accessor">Checks the user's access to a project.</param>
    /// <param name="projects">Projects module API.</param>
    /// <param name="me">The signed-in user.</param>
    /// <param name="json">App JSON settings.</param>
    /// <param name="ct">Cancels the request.</param>
    private static async Task<IResult> AddLink(
        Guid id, LinkRequest req, TicketsDbContext db, IProjectAccess accessor, IProjectsApi projects, ICurrentUser me, IOptions<JsonOptions> json, WorkloadQueries workload, CancellationToken ct)
    {
        var (t, access, error) = await LoadAsync(id, Permissions.TicketEdit, db, accessor, me, ct);
        if (error is not null)
        {
            return error;
        }

        if (req.Type is not { } type)
        {
            return TicketEndpoints.Invalid("type", "Pick a link type.");
        }

        var key = TicketEndpoints.Blank(req.Key)?.ToUpperInvariant();
        if (key is null || await TicketEndpoints.FindByKeyAsync(key, db, accessor, projects, ct) is not var (other, otherAccess) || other.Id == t.Id)
        {
            return TicketEndpoints.Invalid("key", $"There is no other ticket {req.Key} that you can see.");
        }

        if (!await db.Links.AnyAsync(l => l.TicketId == t.Id && l.OtherTicketId == other.Id && l.Type == type, ct))
        {
            db.Links.Add(new TicketLink { TicketId = t.Id, OtherTicketId = other.Id, Type = type });
            db.Links.Add(new TicketLink { TicketId = other.Id, OtherTicketId = t.Id, Type = TicketLink.Reverse(type) });
            var at = DateTimeOffset.UtcNow;
            db.Outbox.Add(new TicketChanged(t.Id, me.Name, at, [new FieldChange("Link", null, $"{Describe(type)} {otherAccess.Key}-{other.Number}")], me.UserId));
            db.Outbox.Add(new TicketChanged(other.Id, me.Name, at, [new FieldChange("Link", null, $"{Describe(TicketLink.Reverse(type))} {access.Key}-{t.Number}")], me.UserId));
            await db.SaveChangesAsync(ct);
        }

        if (type == LinkType.Duplicates && req.CloseDuplicate)
        {
            var done = QaStates.Done(await projects.GetStatusesAsync(t.ProjectId, ct));
            if (done is null)
            {
                return Results.Problem(statusCode: 409, title: "Linked, but this workflow has no Done status to close it.");
            }

            db.ChangeTracker.Clear();
            var closed = await TicketEndpoints.Update(t.Id, new JsonObject { ["statusId"] = done.Id }, db, accessor, projects, me, json, workload, ct);
            if (closed is not NoContent)
            {
                return Results.Problem(statusCode: 403, title: $"Linked, but not closed: {Reason(closed)}");
            }
        }

        return Results.NoContent();
    }

    /// <summary>DELETE …/links/{linkId}: removes the link from both sides.</summary>
    /// <param name="id">The ticket.</param>
    /// <param name="linkId">The link (this ticket's side).</param>
    /// <param name="db">The module database.</param>
    /// <param name="accessor">Checks the user's access to a project.</param>
    /// <param name="me">The signed-in user.</param>
    /// <param name="ct">Cancels the request.</param>
    private static async Task<IResult> RemoveLink(Guid id, Guid linkId, TicketsDbContext db, IProjectAccess accessor, ICurrentUser me, CancellationToken ct)
    {
        var (t, _, error) = await LoadAsync(id, Permissions.TicketEdit, db, accessor, me, ct);
        if (error is not null)
        {
            return error;
        }

        var link = await db.Links.FirstOrDefaultAsync(l => l.Id == linkId && l.TicketId == t.Id, ct);
        if (link is null)
        {
            return PermissionFilters.NotFound();
        }

        var reverse = TicketLink.Reverse(link.Type);
        await db.Links.Where(l => l.Id == link.Id || (l.TicketId == link.OtherTicketId && l.OtherTicketId == t.Id && l.Type == reverse)).ExecuteDeleteAsync(ct);
        return Results.NoContent();
    }

    /// <summary>POST …/checklist: adds an item at the bottom (at most 100).</summary>
    /// <param name="id">The ticket.</param>
    /// <param name="req">The item text.</param>
    /// <param name="db">The module database.</param>
    /// <param name="accessor">Checks the user's access to a project.</param>
    /// <param name="me">The signed-in user.</param>
    /// <param name="ct">Cancels the request.</param>
    private static async Task<IResult> AddItem(Guid id, ChecklistRequest req, TicketsDbContext db, IProjectAccess accessor, ICurrentUser me, CancellationToken ct)
    {
        var (t, _, error) = await LoadAsync(id, Permissions.TicketEdit, db, accessor, me, ct);
        if (error is not null)
        {
            return error;
        }

        if (TicketEndpoints.Blank(req.Text) is not { Length: <= 300 } text)
        {
            return TicketEndpoints.Invalid("text", "Write the item (up to 300 characters).");
        }

        var ranks = await db.Checklist.Where(c => c.TicketId == t.Id).Select(c => c.Rank).ToListAsync(ct);
        if (ranks.Count >= 100)
        {
            return TicketEndpoints.Invalid("text", "A checklist holds up to 100 items.");
        }

        var item = new ChecklistItem { TicketId = t.Id, Text = text, Rank = ranks.Count == 0 ? 1 : ranks.Max() + 1 };
        db.Checklist.Add(item);
        await db.SaveChangesAsync(ct);
        return Results.Ok(new { item.Id, item.Text, item.Done, item.Rank });
    }

    /// <summary>PATCH …/checklist/{itemId}: edit, tick or reorder.</summary>
    /// <param name="id">The ticket.</param>
    /// <param name="itemId">The item.</param>
    /// <param name="req">Fields to change.</param>
    /// <param name="db">The module database.</param>
    /// <param name="accessor">Checks the user's access to a project.</param>
    /// <param name="me">The signed-in user.</param>
    /// <param name="ct">Cancels the request.</param>
    private static async Task<IResult> EditItem(Guid id, Guid itemId, ChecklistRequest req, TicketsDbContext db, IProjectAccess accessor, ICurrentUser me, CancellationToken ct)
    {
        var (t, _, error) = await LoadAsync(id, Permissions.TicketEdit, db, accessor, me, ct);
        if (error is not null)
        {
            return error;
        }

        var item = await db.Checklist.FirstOrDefaultAsync(c => c.Id == itemId && c.TicketId == t.Id, ct);
        if (item is null)
        {
            return PermissionFilters.NotFound();
        }

        if (req.Text is not null)
        {
            if (TicketEndpoints.Blank(req.Text) is not { Length: <= 300 } text)
            {
                return TicketEndpoints.Invalid("text", "Write the item (up to 300 characters).");
            }

            item.Text = text;
        }

        if (req.Rank is { } rank && !double.IsFinite(rank))
        {
            return TicketEndpoints.Invalid("rank", "Rank must be a number.");
        }

        (item.Done, item.Rank) = (req.Done ?? item.Done, req.Rank ?? item.Rank);
        await db.SaveChangesAsync(ct);
        return Results.NoContent();
    }

    /// <summary>DELETE …/checklist/{itemId}.</summary>
    /// <param name="id">The ticket.</param>
    /// <param name="itemId">The item.</param>
    /// <param name="db">The module database.</param>
    /// <param name="accessor">Checks the user's access to a project.</param>
    /// <param name="me">The signed-in user.</param>
    /// <param name="ct">Cancels the request.</param>
    private static async Task<IResult> RemoveItem(Guid id, Guid itemId, TicketsDbContext db, IProjectAccess accessor, ICurrentUser me, CancellationToken ct)
    {
        var (t, _, error) = await LoadAsync(id, Permissions.TicketEdit, db, accessor, me, ct);
        return error ?? (await db.Checklist.Where(c => c.Id == itemId && c.TicketId == t.Id).ExecuteDeleteAsync(ct) == 0 ? PermissionFilters.NotFound() : Results.NoContent());
    }

    /// <summary>POST/DELETE …/watch: the caller starts or stops watching. Anyone who can see the ticket may.</summary>
    /// <param name="id">The ticket.</param>
    /// <param name="on">Start (true) or stop watching.</param>
    /// <param name="db">The module database.</param>
    /// <param name="accessor">Checks the user's access to a project.</param>
    /// <param name="me">The signed-in user.</param>
    /// <param name="ct">Cancels the request.</param>
    private static async Task<IResult> Watch(Guid id, bool on, TicketsDbContext db, IProjectAccess accessor, ICurrentUser me, CancellationToken ct)
    {
        var (t, _, error) = await LoadAsync(id, Permissions.ProjectView, db, accessor, me, ct);
        if (error is not null)
        {
            return error;
        }

        await (on ? db.WatchAsync(t.Id, me.UserId, ct) : db.Watchers.Where(w => w.TicketId == t.Id && w.UserId == me.UserId).ExecuteDeleteAsync(ct));
        return Results.NoContent();
    }

    /// <summary>POST …/watchers: adds a project member as a watcher, or asks them to review.</summary>
    /// <param name="id">The ticket.</param>
    /// <param name="req">The member and the reviewer flag.</param>
    /// <param name="db">The module database.</param>
    /// <param name="accessor">Checks the user's access to a project.</param>
    /// <param name="projects">Projects module API.</param>
    /// <param name="me">The signed-in user.</param>
    /// <param name="ct">Cancels the request.</param>
    private static async Task<IResult> AddWatcher(Guid id, WatcherRequest req, TicketsDbContext db, IProjectAccess accessor, IProjectsApi projects, ICurrentUser me, CancellationToken ct)
    {
        var (t, _, error) = await LoadAsync(id, Permissions.TicketEdit, db, accessor, me, ct);
        if (error is not null)
        {
            return error;
        }

        if (req.UserId is not { } userId || (await projects.GetPeopleAsync(t.ProjectId, ct)).All(p => p.UserId != userId || !p.Active))
        {
            return TicketEndpoints.Invalid("userId", "Pick a member of this project.");
        }

        await db.WatchAsync(t.Id, userId, ct);
        await db.Watchers.Where(w => w.TicketId == t.Id && w.UserId == userId).ExecuteUpdateAsync(s => s.SetProperty(w => w.Reviewer, req.Reviewer), ct);
        return Results.NoContent();
    }

    /// <summary>DELETE …/watchers/{userId}: removes a watcher (or reviewer).</summary>
    /// <param name="id">The ticket.</param>
    /// <param name="userId">The watcher.</param>
    /// <param name="db">The module database.</param>
    /// <param name="accessor">Checks the user's access to a project.</param>
    /// <param name="me">The signed-in user.</param>
    /// <param name="ct">Cancels the request.</param>
    private static async Task<IResult> RemoveWatcher(Guid id, Guid userId, TicketsDbContext db, IProjectAccess accessor, ICurrentUser me, CancellationToken ct)
    {
        var (t, _, error) = await LoadAsync(id, Permissions.TicketEdit, db, accessor, me, ct);
        if (error is not null)
        {
            return error;
        }

        await db.Watchers.Where(w => w.TicketId == t.Id && w.UserId == userId).ExecuteDeleteAsync(ct);
        return Results.NoContent();
    }

    /// <summary>POST /api/tickets/bulk: the same checks as editing one ticket, run per ticket. Answers how many changed and why the rest were skipped.</summary>
    /// <param name="req">Ticket ids and the fields to set.</param>
    /// <param name="db">The module database.</param>
    /// <param name="accessor">Checks the user's access to a project.</param>
    /// <param name="projects">Projects module API.</param>
    /// <param name="me">The signed-in user.</param>
    /// <param name="json">App JSON settings.</param>
    /// <param name="ct">Cancels the request.</param>
    private static async Task<IResult> Bulk(BulkRequest req, TicketsDbContext db, IProjectAccess accessor, IProjectsApi projects, ICurrentUser me, IOptions<JsonOptions> json, WorkloadQueries workload, CancellationToken ct)
    {
        if (!me.IsAuthenticated)
        {
            return Results.Problem(statusCode: 401, title: "Sign in first.");
        }

        var ids = (req.Ids ?? []).Distinct().ToList();
        if (ids.Count is 0 or > BulkMax)
        {
            return TicketEndpoints.Invalid("ids", $"Pick 1 to {BulkMax} tickets.");
        }

        if (req.Changes is not { Count: > 0 } changes || changes.Any(c => !BulkFields.Contains(c.Key)))
        {
            return TicketEndpoints.Invalid("changes", "Bulk edit can change status, assignee, priority, labels, sprint or milestone.");
        }

        // Keys for the skipped list; tickets the caller can't see stay "not found" without a key.
        var keys = new Dictionary<Guid, string>();
        foreach (var row in await db.Tickets.Where(t => ids.Contains(t.Id)).Select(t => new { t.Id, t.ProjectId, t.Number }).ToListAsync(ct))
        {
            if (await accessor.GetAsync(row.ProjectId, ct) is { } p)
            {
                keys[row.Id] = $"{p.Key}-{row.Number}";
            }
        }

        var changed = 0;
        var skipped = new List<object>();
        foreach (var id in ids)
        {
            var result = await TicketEndpoints.Update(id, (JsonObject)changes.DeepClone(), db, accessor, projects, me, json, workload, ct);
            db.ChangeTracker.Clear(); // a refused ticket must not leave half-made changes for the next save
            if (result is NoContent)
            {
                changed++;
            }
            else
            {
                skipped.Add(new { Id = id, Key = keys.GetValueOrDefault(id), Reason = Reason(result) });
            }
        }

        return Results.Ok(new { Changed = changed, Skipped = skipped });
    }

    /// <summary>POST …/clone: a copy in the same project (first status, no sprint), optionally with its sub-tasks and attachment links.</summary>
    /// <param name="id">The ticket.</param>
    /// <param name="req">Clone options.</param>
    /// <param name="db">The module database.</param>
    /// <param name="accessor">Checks the user's access to a project.</param>
    /// <param name="projects">Projects module API.</param>
    /// <param name="me">The signed-in user.</param>
    /// <param name="ct">Cancels the request.</param>
    private static async Task<IResult> Clone(Guid id, CloneRequest? req, TicketsDbContext db, IProjectAccess accessor, IProjectsApi projects, ICurrentUser me, CancellationToken ct)
    {
        var (t, access, error) = await LoadAsync(id, Permissions.TicketCreate, db, accessor, me, ct);
        if (error is not null)
        {
            return error;
        }

        req ??= new CloneRequest();
        var firstStatus = (await projects.GetStatusesAsync(t.ProjectId, ct))[0].Id;
        await using var tx = await db.Database.BeginTransactionAsync(ct);

        // Copy(source, parentId, title): one copy with the next number.
        async Task<Ticket> Copy(Ticket source, Guid? parentId, string title)
        {
            var number = await db.NextNumberAsync(source.ProjectId, ct);
            var copy = new Ticket
            {
                ProjectId = source.ProjectId, Number = number, Rank = number, Type = source.Type, ParentId = parentId, Title = title,
                Description = source.Description, StatusId = firstStatus, AssigneeUserId = source.AssigneeUserId, Priority = source.Priority,
                Points = source.Points, Hours = source.Hours, Labels = [.. source.Labels], DueDate = source.DueDate, MilestoneId = source.MilestoneId,
                Steps = source.Steps, Expected = source.Expected, Actual = source.Actual, Environment = source.Environment, Severity = source.Severity,
                Fields = source.Fields, ReporterUserId = me.UserId,
            };
            db.Tickets.Add(copy);
            db.Outbox.Add(new TicketCreated(copy.Id, copy.ProjectId, me.Name, copy.CreatedAt, me.UserId));
            if (req.Attachments)
            {
                db.Outbox.Add(new TicketCloned(source.Id, copy.Id));
            }

            await db.WatchAsync(copy.Id, me.UserId, ct);
            return copy;
        }

        var title = $"Copy of {t.Title}";
        var clone = await Copy(t, t.ParentId, title.Length > 200 ? title[..200] : title);
        // Sub-tasks only: an epic's stories are their own work and are not copied.
        if (req.SubTasks && t.Type is TicketType.Story or TicketType.Task or TicketType.Bug)
        {
            foreach (var sub in await db.Tickets.AsNoTracking().Where(x => x.ParentId == t.Id && x.Type == TicketType.SubTask).OrderBy(x => x.Number).ToListAsync(ct))
            {
                await Copy(sub, clone.Id, sub.Title);
            }
        }

        await db.SaveChangesAsync(ct);
        await tx.CommitAsync(ct);
        return Results.Created($"/api/tickets/{access.Key}-{clone.Number}", new { clone.Id, Key = $"{access.Key}-{clone.Number}" });
    }

    /// <summary>
    /// POST …/move: moves a ticket (and its sub-tasks) to another project. Each gets a new key there; the old key keeps opening it.
    /// Statuses map by category; sprint, milestone, custom fields and an epic link are left behind (they belong to the old project).
    /// </summary>
    /// <param name="id">The ticket.</param>
    /// <param name="req">The target project.</param>
    /// <param name="db">The module database.</param>
    /// <param name="accessor">Checks the user's access to a project.</param>
    /// <param name="projects">Projects module API.</param>
    /// <param name="me">The signed-in user.</param>
    /// <param name="ct">Cancels the request.</param>
    private static async Task<IResult> Move(Guid id, MoveRequest req, TicketsDbContext db, IProjectAccess accessor, IProjectsApi projects, ICurrentUser me, CancellationToken ct)
    {
        var (t, from, error) = await LoadAsync(id, Permissions.TicketEdit, db, accessor, me, ct);
        if (error is not null)
        {
            return error;
        }

        if (t.Type == TicketType.SubTask)
        {
            return TicketEndpoints.Invalid("projectId", "Move the parent ticket; its sub-tasks move with it.");
        }

        var to = req.ProjectId is { } pid && pid != t.ProjectId ? await accessor.GetAsync(pid, ct) : null;
        if (to is null)
        {
            return TicketEndpoints.Invalid("projectId", "Pick another project you can see.");
        }

        if (!to.Can(Permissions.TicketCreate))
        {
            return Results.Problem(statusCode: 403, title: $"You can't create tickets in {to.Name}.");
        }

        var oldStatuses = await projects.GetStatusesAsync(t.ProjectId, ct);
        var newStatuses = await projects.GetStatusesAsync(to.ProjectId, ct);
        var members = (await projects.GetPeopleAsync(to.ProjectId, ct)).Select(p => p.UserId).ToHashSet();
        var moving = new List<Ticket> { t };
        moving.AddRange(await db.Tickets.Where(x => x.ParentId == t.Id && x.Type == TicketType.SubTask).OrderBy(x => x.Number).ToListAsync(ct));

        await using var tx = await db.Database.BeginTransactionAsync(ct);
        var now = DateTimeOffset.UtcNow;
        foreach (var x in moving)
        {
            db.KeyAliases.Add(new TicketKeyAlias { ProjectId = x.ProjectId, Number = x.Number, TicketId = x.Id });
            var oldStatus = oldStatuses.FirstOrDefault(s => s.Id == x.StatusId);
            var newStatus = MapStatus(oldStatus, newStatuses);
            var number = await db.NextNumberAsync(to.ProjectId, ct);
            List<FieldChange> changes = [new("Project", $"{from.Key}-{x.Number}", $"{to.Key}-{number}")];
            if (oldStatus?.Name != newStatus.Name)
            {
                changes.Add(new("Status", oldStatus?.Name, newStatus.Name));
            }

            (x.ProjectId, x.Number, x.Rank, x.StatusId) = (to.ProjectId, number, number, newStatus.Id);
            (x.SprintId, x.MilestoneId, x.Fields) = (null, null, null);
            x.AssigneeUserId = x.AssigneeUserId is { } a && members.Contains(a) ? a : null;
            x.ParentId = x == t ? null : x.ParentId;
            x.UpdatedAt = now;
            db.Outbox.Add(new TicketChanged(x.Id, me.Name, now, changes, me.UserId));
        }

        var ids = moving.Select(x => x.Id).ToList();
        // An epic's stories stay in the old project, so they leave the epic.
        await db.Tickets.Where(x => x.ParentId == t.Id && x.Type != TicketType.SubTask).ExecuteUpdateAsync(s => s.SetProperty(x => x.ParentId, (Guid?)null), ct);
        await db.TimeEntries.Where(e => ids.Contains(e.TicketId)).ExecuteUpdateAsync(s => s.SetProperty(e => e.ProjectId, to.ProjectId), ct);
        await db.Timers.Where(e => ids.Contains(e.TicketId)).ExecuteUpdateAsync(s => s.SetProperty(e => e.ProjectId, to.ProjectId), ct);
        db.Outbox.Add(new TicketsMoved(ids, to.ProjectId));
        await db.SaveChangesAsync(ct);
        await tx.CommitAsync(ct);
        return Results.Ok(new { t.Id, Key = $"{to.Key}-{t.Number}" });
    }

    /// <summary>Same name in the same category, else that category's first status, else the first status.</summary>
    /// <param name="from">The status in the old project.</param>
    /// <param name="target">The new project's statuses, in workflow order.</param>
    internal static StatusInfo MapStatus(StatusInfo? from, IReadOnlyList<StatusInfo> target) =>
        target.FirstOrDefault(s => s.Category == from?.Category && s.Name.Equals(from.Name, StringComparison.OrdinalIgnoreCase))
        ?? target.FirstOrDefault(s => s.Category == from?.Category)
        ?? target[0];

    /// <summary>Link type as a phrase for the history.</summary>
    /// <param name="type">The link type.</param>
    private static string Describe(LinkType type) => type switch
    {
        LinkType.Relates => "relates to",
        LinkType.Duplicates => "duplicates",
        LinkType.DuplicatedBy => "is duplicated by",
        LinkType.Blocks => "blocks",
        _ => "is blocked by",
    };

    /// <summary>The message of a refused single-ticket edit.</summary>
    /// <param name="result">The refused result.</param>
    private static string Reason(IResult result) => result switch
    {
        IValueHttpResult { Value: HttpValidationProblemDetails v } => v.Errors.Values.SelectMany(e => e).FirstOrDefault() ?? v.Title ?? "Invalid value.",
        IValueHttpResult { Value: ProblemDetails p } => p.Title ?? "Refused.",
        _ => "Refused.",
    };
}
