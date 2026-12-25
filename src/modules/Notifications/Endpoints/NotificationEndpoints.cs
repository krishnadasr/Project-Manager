using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.EntityFrameworkCore;
using Notifications.Domain;
using Notifications.Infrastructure;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;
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
        // Admin console: this org's email. The queue table is not tenant-filtered, so the org is in every query here.
        app.MapGet("/api/org/email-queue", async (NotificationsDbContext db, ICurrentUser me, TimeProvider time, CancellationToken ct) =>
        {
            var (orgId, dayAgo) = (me.OrgId, time.GetUtcNow().AddDays(-1));
            var mine = db.Emails.Where(e => e.OrgId == orgId);
            return Results.Ok(new
            {
                Pending = await mine.CountAsync(e => e.Status == EmailStatus.Pending, ct),
                Failed = await mine.CountAsync(e => e.Status == EmailStatus.Failed, ct),
                SentToday = await mine.CountAsync(e => e.SentAt > dayAgo, ct),
                Items = await mine.Where(e => e.Status != EmailStatus.Sent).OrderByDescending(e => e.CreatedAt).Take(50)
                    .Select(e => new { e.Id, e.To, e.Subject, e.Status, e.Attempts, e.Error, e.CreatedAt }).ToListAsync(ct),
            });
        }).RequireOrgPermission(Permissions.OrgAdmin);
        var group = app.MapGroup("/api/notifications").AddEndpointFilter(async (ctx, next) =>
            ctx.HttpContext.RequestServices.GetService(typeof(ICurrentUser)) is ICurrentUser { IsAuthenticated: true }
                ? await next(ctx)
                : Results.Problem(statusCode: 401, title: "Sign in first."));

        group.MapGet("/", async (string? filter, NotificationsDbContext db, ICurrentUser me, CancellationToken ct) =>
        {
            var query = db.Notifications.Where(n => n.UserId == me.UserId && n.InApp);
            query = filter switch
            {
                "mentions" => query.Where(n => n.Kind == NotificationKind.Mention),
                "assigned" => query.Where(n => n.Kind == NotificationKind.Assigned),
                "blockers" => query.Where(n => n.Kind == NotificationKind.Blocked || n.Kind == NotificationKind.Escalated),
                "unread" => query.Where(n => n.ReadAt == null),
                _ => query,
            };
            return Results.Ok(await query.OrderByDescending(n => n.CreatedAt).Take(100)
                .Select(n => new { n.Id, n.Kind, n.TicketKey, n.TicketTitle, n.ActorName, n.Text, n.CreatedAt, Read = n.ReadAt != null, n.Path, n.Count })
                .ToListAsync(ct));
        });

        group.MapGet("/unread-count", async (NotificationsDbContext db, ICurrentUser me, CancellationToken ct) =>
            Results.Ok(new { count = await db.Notifications.CountAsync(n => n.UserId == me.UserId && n.InApp && n.ReadAt == null, ct) }));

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

        // FR-10.1 preferences: the user's own row only (keyed by the signed-in user).
        var me = app.MapGroup("/api/me").AddEndpointFilter(async (ctx, next) =>
            ctx.HttpContext.RequestServices.GetService(typeof(ICurrentUser)) is ICurrentUser { IsAuthenticated: true }
                ? await next(ctx)
                : Results.Problem(statusCode: 401, title: "Sign in first."));
        me.MapGet("/notifications", async (NotificationsDbContext db, ICurrentUser user, CancellationToken ct) =>
            Results.Ok(View(await db.Settings.AsNoTracking().FirstOrDefaultAsync(s => s.UserId == user.UserId, ct))));
        me.MapPut("/notifications", async (PrefsRequest req, NotificationsDbContext db, ICurrentUser user, CancellationToken ct) =>
        {
            var valid = NotificationPrefs.Grid.SelectMany(g => g.Channels.Select(c => NotificationPrefs.Key(g.Kind, c))).ToHashSet();
            if (req.Enabled is null || req.Enabled.Any(e => !valid.Contains(e)) || req.WorkingDays is null || req.WorkingDays.Any(d => d is < 0 or > 6))
            {
                return Results.Problem(statusCode: 400, title: "Some settings are not valid.");
            }

            var s = await SettingsAsync(db, user.UserId, ct);
            (s.Enabled, s.WorkingDays, s.StandupAt) = ([.. req.Enabled.Distinct()], [.. req.WorkingDays.Distinct().Order()], req.StandupAt);
            await db.SaveChangesAsync(ct);
            return Results.Ok(View(s));
        });
        me.MapPut("/time-zone", async (TimeZoneRequest req, NotificationsDbContext db, ICurrentUser user, CancellationToken ct) =>
        {
            if (req.TimeZone is not { Length: > 0 and <= 64 } zone || !TimeZoneInfo.TryFindSystemTimeZoneById(zone, out _))
            {
                return Results.Problem(statusCode: 400, title: "Unknown time zone.");
            }

            var s = await SettingsAsync(db, user.UserId, ct);
            // The browser's zone only fills an empty setting; the one picked in the profile stays.
            if (s.TimeZone != zone && !(req.Auto && s.TimeZone is not null))
            {
                s.TimeZone = zone;
                await db.SaveChangesAsync(ct);
            }

            return Results.NoContent();
        });

        // Signed link from an email: works without signing in, changes only the one setting it names.
        app.MapPost("/api/public/unsubscribe", async (UnsubscribeRequest req, IServiceProvider sp, IConfiguration config, CancellationToken ct) =>
        {
            if (UnsubscribeTokens.Read(config, req.Token, DateTimeOffset.UtcNow) is not var (orgId, userId, target))
            {
                return Results.Problem(statusCode: 400, title: "This link is not valid any more. Change your settings in Profile → Notifications.");
            }

            using var asOrg = sp.GetRequiredService<TenantContext>().Use(orgId);
            var db = sp.GetRequiredService<NotificationsDbContext>();
            var s = await SettingsAsync(db, userId, ct);
            var off = target == nameof(Channel.Digest)
                ? NotificationPrefs.Grid.Select(g => NotificationPrefs.Key(g.Kind, Channel.Digest)).ToList()
                : Enum.TryParse<NotificationKind>(target, out var kind) ? [NotificationPrefs.Key(kind, Channel.Email)] : [];
            s.Enabled = [.. (s.Enabled ?? [.. NotificationPrefs.Defaults]).Except(off)];
            await db.SaveChangesAsync(ct);
            var label = NotificationPrefs.Grid.FirstOrDefault(g => g.Kind.ToString() == target).Label;
            return Results.Ok(new { Setting = target == nameof(Channel.Digest) ? "Daily digest emails" : $"Emails for “{label ?? target}”" });
        }).RequireRateLimiting("public");
    }

    /// <summary>The user's settings row, created with defaults when missing (tracked).</summary>
    /// <param name="db">The module database.</param>
    /// <param name="userId">The user.</param>
    /// <param name="ct">Cancels the request.</param>
    private static async Task<NotificationSettings> SettingsAsync(NotificationsDbContext db, Guid userId, CancellationToken ct)
    {
        var s = await db.Settings.FirstOrDefaultAsync(x => x.UserId == userId, ct);
        if (s is null)
        {
            s = new NotificationSettings { UserId = userId };
            db.Settings.Add(s);
            try
            {
                await db.SaveChangesAsync(ct);
            }
            catch (DbUpdateException ex) when (ex.InnerException is PostgresException { SqlState: PostgresErrorCodes.UniqueViolation })
            {
                db.Entry(s).State = EntityState.Detached; // another request of the same user just made the row
                s = await db.Settings.FirstAsync(x => x.UserId == userId, ct);
            }
        }

        return s;
    }

    /// <summary>The preferences grid as the profile page shows it.</summary>
    /// <param name="s">The settings row, or null for defaults.</param>
    private static object View(NotificationSettings? s) => new
    {
        Kinds = NotificationPrefs.Grid.Select(g => new
        {
            Kind = g.Kind.ToString(), g.Label, Channels = g.Channels.Select(c => c.ToString()),
            On = g.Channels.Where(c => NotificationPrefs.On(s, g.Kind, c)).Select(c => c.ToString()),
        }),
        TimeZone = s?.TimeZone ?? NotificationPrefs.DefaultTimeZone,
        WorkingDays = s?.WorkingDays ?? [1, 2, 3, 4, 5],
        StandupAt = s is null ? new TimeOnly(17, 30) : s.StandupAt,
    };
}

/// <summary>Notification settings form.</summary>
/// <param name="Enabled">"Kind.Channel" pairs that are on.</param>
/// <param name="WorkingDays">Working weekdays (0 = Sunday).</param>
/// <param name="StandupAt">When My Day offers the standup; null = off.</param>
public sealed record PrefsRequest(string[]? Enabled, int[]? WorkingDays, TimeOnly? StandupAt);

/// <summary>The browser's time zone.</summary>
/// <param name="TimeZone">IANA id.</param>
public sealed record TimeZoneRequest(string? TimeZone, bool Auto = false);

/// <summary>Unsubscribe link token.</summary>
/// <param name="Token">The token from the email link.</param>
public sealed record UnsubscribeRequest(string? Token);
