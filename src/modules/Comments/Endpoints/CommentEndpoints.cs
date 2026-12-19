using Comments.Domain;
using Comments.Infrastructure;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.EntityFrameworkCore;
using Platform;
using Projects.Application;
using Tickets.Application;

namespace Comments.Endpoints;

/// <summary>New or edited comment.</summary>
/// <param name="Body">Comment text.</param>
/// <param name="Mentions">Mentioned user ids.</param>
public sealed record CommentRequest(string? Body, Guid[]? Mentions);

/// <summary>FR-6: comments on tickets with @mentions. Read = project view; write = ticket edit; edit/delete = your own only.</summary>
public static class CommentEndpoints
{
    /// <summary>Maps comment list/add under a ticket, and edit/delete by comment id.</summary>
    /// <param name="app">The route builder.</param>
    public static void MapCommentEndpoints(this IEndpointRouteBuilder app)
    {
        app.MapGet("/api/tickets/{ticketId:guid}/comments", List);
        app.MapPost("/api/tickets/{ticketId:guid}/comments", Add);
        app.MapPatch("/api/comments/{id:guid}", Edit);
        app.MapDelete("/api/comments/{id:guid}", Delete);
    }

    /// <summary>GET /api/tickets/{ticketId}/comments: the ticket's comments, oldest first.</summary>
    /// <param name="ticketId">The ticket.</param>
    /// <param name="db">The module database.</param>
    /// <param name="tickets">Tickets module API.</param>
    /// <param name="access">Checks the user's access to a project.</param>
    /// <param name="me">The signed-in user.</param>
    /// <param name="ct">Cancels the request.</param>
    private static async Task<IResult> List(Guid ticketId, CommentsDbContext db, ITicketsApi tickets, IProjectAccess access, ICurrentUser me, CancellationToken ct)
    {
        if (await CheckAsync(ticketId, null, tickets, access, me, ct) is { Error: { } error })
        {
            return error;
        }

        var rows = await db.Comments.Where(c => c.TicketId == ticketId).OrderBy(c => c.CreatedAt).Take(500).ToListAsync(ct);
        return Results.Ok(rows.Select(c => View(c, me.UserId)));
    }

    /// <summary>POST /api/tickets/{ticketId}/comments: posts a comment and queues mention notifications.</summary>
    /// <param name="ticketId">The ticket.</param>
    /// <param name="req">Comment body and mentioned user ids.</param>
    /// <param name="db">The module database.</param>
    /// <param name="tickets">Tickets module API.</param>
    /// <param name="access">Checks the user's access to a project.</param>
    /// <param name="projects">Projects module API.</param>
    /// <param name="me">The signed-in user.</param>
    /// <param name="ct">Cancels the request.</param>
    private static async Task<IResult> Add(
        Guid ticketId, CommentRequest req, CommentsDbContext db, ITicketsApi tickets, IProjectAccess access, IProjectsApi projects, ICurrentUser me, CancellationToken ct)
    {
        var check = await CheckAsync(ticketId, Permissions.TicketEdit, tickets, access, me, ct);
        if (check.Error is { } error)
        {
            return error;
        }

        if (Validate(req.Body) is { } invalid)
        {
            return invalid;
        }

        var (ticket, project) = (check.Ticket!, check.Access!);
        var comment = new Comment
        {
            ProjectId = ticket.ProjectId,
            TicketId = ticketId,
            AuthorUserId = me.UserId,
            AuthorName = me.Name,
            Body = req.Body!.Trim(),
            Mentions = await CleanMentionsAsync(req.Mentions, ticket.ProjectId, projects, ct),
        };
        db.Comments.Add(comment);
        db.Outbox.Add(new CommentAdded(
            comment.Id, ticketId, $"{project.Key}-{ticket.Number}", ticket.Title, me.UserId, me.Name,
            comment.Body.Length > 140 ? comment.Body[..140] + "…" : comment.Body,
            comment.Mentions.Where(m => m != me.UserId).ToList(), comment.CreatedAt));
        await db.SaveChangesAsync(ct);
        await tickets.WatchAsync(ticketId, me.UserId, ct); // commenting auto-watches (FR-4.6)
        return Results.Created($"/api/comments/{comment.Id}", View(comment, me.UserId));
    }

    /// <summary>Editing never sends new mention notifications (only the first post does).</summary>
    /// <param name="id">The comment.</param>
    /// <param name="req">New body and mentions.</param>
    /// <param name="db">The module database.</param>
    /// <param name="tickets">Tickets module API.</param>
    /// <param name="access">Checks the user's access to a project.</param>
    /// <param name="projects">Projects module API.</param>
    /// <param name="me">The signed-in user.</param>
    /// <param name="ct">Cancels the request.</param>
    private static async Task<IResult> Edit(
        Guid id, CommentRequest req, CommentsDbContext db, ITicketsApi tickets, IProjectAccess access, IProjectsApi projects, ICurrentUser me, CancellationToken ct)
    {
        var comment = await db.Comments.FirstOrDefaultAsync(c => c.Id == id && c.DeletedAt == null, ct);
        if (comment is null)
        {
            return PermissionFilters.NotFound();
        }

        var check = await CheckAsync(comment.TicketId, Permissions.TicketEdit, tickets, access, me, ct);
        if (check.Error is { } error)
        {
            return error;
        }

        if (comment.AuthorUserId != me.UserId)
        {
            return Results.Problem(statusCode: 403, title: "You can edit only your own comments.");
        }

        if (Validate(req.Body) is { } invalid)
        {
            return invalid;
        }

        comment.Body = req.Body!.Trim();
        comment.Mentions = await CleanMentionsAsync(req.Mentions, check.Ticket!.ProjectId, projects, ct);
        comment.EditedAt = DateTimeOffset.UtcNow;
        await db.SaveChangesAsync(ct);
        return Results.Ok(View(comment, me.UserId));
    }

    /// <summary>DELETE /api/comments/{id}: blanks your own comment (it shows as deleted).</summary>
    /// <param name="id">The comment.</param>
    /// <param name="db">The module database.</param>
    /// <param name="tickets">Tickets module API.</param>
    /// <param name="access">Checks the user's access to a project.</param>
    /// <param name="me">The signed-in user.</param>
    /// <param name="ct">Cancels the request.</param>
    private static async Task<IResult> Delete(Guid id, CommentsDbContext db, ITicketsApi tickets, IProjectAccess access, ICurrentUser me, CancellationToken ct)
    {
        var comment = await db.Comments.FirstOrDefaultAsync(c => c.Id == id && c.DeletedAt == null, ct);
        if (comment is null)
        {
            return PermissionFilters.NotFound();
        }

        if (await CheckAsync(comment.TicketId, Permissions.TicketEdit, tickets, access, me, ct) is { Error: { } error })
        {
            return error;
        }

        if (comment.AuthorUserId != me.UserId)
        {
            return Results.Problem(statusCode: 403, title: "You can delete only your own comments.");
        }

        comment.DeletedAt = DateTimeOffset.UtcNow;
        comment.Body = "";
        comment.Mentions = [];
        await db.SaveChangesAsync(ct);
        return Results.NoContent();
    }

    /// <summary>Result of CheckAsync: an error, or the ticket and access.</summary>
    /// <param name="Error">Problem to return; null when allowed.</param>
    /// <param name="Ticket">The ticket.</param>
    /// <param name="Access">The caller's project access.</param>
    private sealed record Check(IResult? Error, TicketRef? Ticket = null, ProjectAccess? Access = null);

    /// <summary>401 signed out, 404 when the ticket or its project isn't visible, 403 when the permission is missing.</summary>
    /// <param name="ticketId">The ticket.</param>
    /// <param name="permission">Project permission needed; null to only need view.</param>
    /// <param name="tickets">Tickets module API.</param>
    /// <param name="access">Checks the user's access to a project.</param>
    /// <param name="me">The signed-in user.</param>
    /// <param name="ct">Cancels the request.</param>
    private static async Task<Check> CheckAsync(Guid ticketId, string? permission, ITicketsApi tickets, IProjectAccess access, ICurrentUser me, CancellationToken ct)
    {
        if (!me.IsAuthenticated)
        {
            return new(Results.Problem(statusCode: 401, title: "Sign in first."));
        }

        var ticket = await tickets.GetAsync(ticketId, ct);
        var project = ticket is null ? null : await access.GetAsync(ticket.ProjectId, ct);
        if (ticket is null || project is null)
        {
            return new(PermissionFilters.NotFound());
        }

        if (permission is not null && !project.Can(permission))
        {
            return new(project.IsArchived ? PermissionFilters.Archived() : PermissionFilters.Forbidden());
        }

        return new(null, ticket, project);
    }

    /// <summary>Only joined project members can be mentioned; anyone else is dropped silently.</summary>
    /// <param name="mentions">User ids sent by the client.</param>
    /// <param name="projectId">The project.</param>
    /// <param name="projects">Projects module API.</param>
    /// <param name="ct">Cancels the request.</param>
    private static async Task<List<Guid>> CleanMentionsAsync(Guid[]? mentions, Guid projectId, IProjectsApi projects, CancellationToken ct)
    {
        if (mentions is not { Length: > 0 })
        {
            return [];
        }

        var members = (await projects.GetPeopleAsync(projectId, ct)).Select(p => p.UserId).ToHashSet();
        return mentions.Where(members.Contains).Distinct().Take(CommentRules.MaxMentions).ToList();
    }

    /// <summary>Null when the body is non-empty and within the length limit.</summary>
    /// <param name="body">Comment text.</param>
    private static IResult? Validate(string? body) =>
        string.IsNullOrWhiteSpace(body) || body.Trim().Length > CommentRules.MaxLength
            ? Results.ValidationProblem(new Dictionary<string, string[]> { ["body"] = [$"Write a comment (up to {CommentRules.MaxLength} characters)."] })
            : null;

    /// <summary>A comment as the client sees it, with "mine" set for the caller.</summary>
    /// <param name="c">The comment.</param>
    /// <param name="me">The caller's user id.</param>
    private static object View(Comment c, Guid me) => new
    {
        c.Id,
        c.AuthorUserId,
        c.AuthorName,
        c.Body,
        c.Mentions,
        c.CreatedAt,
        c.EditedAt,
        Deleted = c.DeletedAt is not null,
        Mine = c.AuthorUserId == me,
    };
}
