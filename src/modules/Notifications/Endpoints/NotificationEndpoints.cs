using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.EntityFrameworkCore;
using Notifications.Domain;
using Notifications.Infrastructure;
using Platform;

namespace Notifications.Endpoints;

/// <summary>FR-10: your own notifications only (org filter + user id).</summary>
public static class NotificationEndpoints
{
    /// <summary>Maps the SignalR hub and /api/notifications (list, unread count, mark read, mark all read) for the signed-in user.</summary>
    /// <param name="app">The route builder.</param>
    public static void MapNotificationEndpoints(this IEndpointRouteBuilder app)
    {
        app.MapHub<NotificationsHub>("/api/hubs/notifications");
        var group = app.MapGroup("/api/notifications").AddEndpointFilter(async (ctx, next) =>
            ctx.HttpContext.RequestServices.GetService(typeof(ICurrentUser)) is ICurrentUser { IsAuthenticated: true }
                ? await next(ctx)
                : Results.Problem(statusCode: 401, title: "Sign in first."));

        group.MapGet("/", async (string? filter, NotificationsDbContext db, ICurrentUser me, CancellationToken ct) =>
        {
            var query = db.Notifications.Where(n => n.UserId == me.UserId);
            query = filter switch
            {
                "mentions" => query.Where(n => n.Kind == NotificationKind.Mention),
                "assigned" => query.Where(n => n.Kind == NotificationKind.Assigned),
                "blockers" => query.Where(n => n.Kind == NotificationKind.Blocked),
                "unread" => query.Where(n => n.ReadAt == null),
                _ => query,
            };
            return Results.Ok(await query.OrderByDescending(n => n.CreatedAt).Take(100)
                .Select(n => new { n.Id, n.Kind, n.TicketKey, n.TicketTitle, n.ActorName, n.Text, n.CreatedAt, Read = n.ReadAt != null })
                .ToListAsync(ct));
        });

        group.MapGet("/unread-count", async (NotificationsDbContext db, ICurrentUser me, CancellationToken ct) =>
            Results.Ok(new { count = await db.Notifications.CountAsync(n => n.UserId == me.UserId && n.ReadAt == null, ct) }));

        // Someone else's id simply updates nothing: same answer, nothing to probe.
        group.MapPost("/{id:guid}/read", async (Guid id, NotificationsDbContext db, ICurrentUser me, CancellationToken ct) =>
        {
            await db.Notifications.Where(n => n.Id == id && n.UserId == me.UserId && n.ReadAt == null)
                .ExecuteUpdateAsync(s => s.SetProperty(n => n.ReadAt, DateTimeOffset.UtcNow), ct);
            return Results.NoContent();
        });

        group.MapPost("/read-all", async (NotificationsDbContext db, ICurrentUser me, CancellationToken ct) =>
        {
            await db.Notifications.Where(n => n.UserId == me.UserId && n.ReadAt == null)
                .ExecuteUpdateAsync(s => s.SetProperty(n => n.ReadAt, DateTimeOffset.UtcNow), ct);
            return Results.NoContent();
        });
    }
}
