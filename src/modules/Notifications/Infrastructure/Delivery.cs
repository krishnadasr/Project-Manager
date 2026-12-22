using System.Security.Cryptography;
using System.Text;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using Notifications.Domain;
using Orgs.Application;
using Platform;

namespace Notifications.Infrastructure;

/// <summary>
/// Delivers one event to its recipients by their preferences (FR-10): the bell (with batching), an email right away, and/or the daily digest.
/// One row per (event, user), so a watcher who is also the assignee gets one notification, and replays send nothing twice.
/// </summary>
public sealed class NotificationDelivery(NotificationsDbContext db, IOrgsApi orgs, IEmailSender email, IConfiguration config, IOptions<NotificationRules> rules)
{
    /// <summary>Delivers to each user once.</summary>
    /// <param name="users">Recipients (duplicates are ignored).</param>
    /// <param name="make">Builds the user's notification.</param>
    /// <param name="ct">Cancels the work.</param>
    public async Task DeliverAsync(IEnumerable<Guid> users, Func<Guid, Notification> make, CancellationToken ct)
    {
        foreach (var userId in users.Distinct())
        {
            var n = make(userId);
            var settings = await db.Settings.FirstOrDefaultAsync(s => s.UserId == userId, ct);
            var (inApp, mail, digest) = (NotificationPrefs.On(settings, n.Kind, Channel.InApp), NotificationPrefs.On(settings, n.Kind, Channel.Email), NotificationPrefs.On(settings, n.Kind, Channel.Digest));
            if ((!inApp && !mail && !digest) || await db.Notifications.AnyAsync(x => x.SourceId == n.SourceId && x.UserId == userId, ct))
            {
                continue; // all off, or this event was already delivered (outbox replay)
            }

            (n.InApp, n.DigestPending) = (inApp, digest);
            if (inApp)
            {
                await FoldAsync(n, ct);
            }

            db.Notifications.Add(n);
            await db.SaveChangesAsync(ct);
            if (inApp)
            {
                await db.PingAsync(userId, ct);
            }

            if (mail && await orgs.GetMemberAsync(userId, ct) is { } member)
            {
                var unsubscribe = UnsubscribeTokens.Link(config, db.CurrentOrgId, userId, n.Kind.ToString());
                await email.SendAsync(member.Email, Subject(n),
                    $"Hi {member.Name},\n\n{Line(n)}\n\nOpen it: {AppUrls.Base(config)}{PathOf(n)}\n\nStop these emails: {unsubscribe}\n", ct);
            }
        }
    }

    /// <summary>
    /// Batching: when the user already has more than <see cref="NotificationRules.BatchOver"/> unread items on this ticket within the window,
    /// they fold into one "N updates on KEY" item and later events join it.
    /// </summary>
    /// <param name="n">The new in-app notification.</param>
    /// <param name="ct">Cancels the work.</param>
    private async Task FoldAsync(Notification n, CancellationToken ct)
    {
        if (n.TicketId == Guid.Empty || n.Path is not null)
        {
            return;
        }

        var since = n.CreatedAt.AddMinutes(-rules.Value.BatchWindowMinutes);
        var recent = await db.Notifications.Where(x => x.UserId == n.UserId && x.TicketId == n.TicketId && x.InApp && x.ReadAt == null && x.CreatedAt >= since).ToListAsync(ct);
        if (recent.FirstOrDefault(x => x.Kind == NotificationKind.Updates) is { } batch)
        {
            batch.Count++;
            (batch.Text, batch.CreatedAt, n.InApp) = ($"{batch.Count} updates on {n.TicketKey}", n.CreatedAt, false);
        }
        else if (recent.Count >= rules.Value.BatchOver)
        {
            recent.ForEach(x => x.InApp = false);
            n.InApp = false;
            db.Notifications.Add(new Notification
            {
                UserId = n.UserId, Kind = NotificationKind.Updates, SourceId = Guid.CreateVersion7(), TicketId = n.TicketId, TicketKey = n.TicketKey,
                TicketTitle = n.TicketTitle, ActorName = n.ActorName, Count = recent.Count + 1, Text = $"{recent.Count + 1} updates on {n.TicketKey}", CreatedAt = n.CreatedAt,
            });
        }
    }

    /// <summary>Email subject (and the first part of a digest line).</summary>
    /// <param name="n">The notification.</param>
    public static string Subject(Notification n) => n.Kind switch
    {
        NotificationKind.Mention => $"{n.ActorName} mentioned you on {n.TicketKey}",
        NotificationKind.Assigned => $"{n.ActorName} assigned you {n.TicketKey}",
        NotificationKind.Blocked => $"{n.TicketKey} is blocked",
        NotificationKind.StatusChanged => $"{n.TicketKey} moved to {n.Text}",
        NotificationKind.Escalated => $"Escalated: {n.TicketKey} is still blocked",
        NotificationKind.DueSoon => $"{n.TicketKey} is due soon",
        NotificationKind.Overdue => $"{n.TicketKey} is overdue",
        NotificationKind.RunAssigned => $"{n.ActorName} assigned you the test run {n.TicketTitle}",
        NotificationKind.QaFailed => $"QA failed {n.TicketKey}",
        NotificationKind.Standup => $"{n.ActorName} posted a standup",
        _ => $"Updates on {n.TicketKey}",
    };

    /// <summary>One line: subject, title and the extra text.</summary>
    /// <param name="n">The notification.</param>
    public static string Line(Notification n) =>
        n.Kind switch
        {
            NotificationKind.Standup => $"{Subject(n)} ({n.TicketTitle}): {n.Text}",
            NotificationKind.RunAssigned => Subject(n),
            NotificationKind.StatusChanged => $"{Subject(n)}: {n.TicketTitle}",
            _ => $"{Subject(n)}: {n.TicketTitle}" + (n.Text is { Length: > 0 } t ? $"\n  “{t}”" : ""),
        };

    /// <summary>The app path a notification opens.</summary>
    /// <param name="n">The notification.</param>
    public static string PathOf(Notification n) => n.Path ?? (n.Kind == NotificationKind.Standup ? "/app/my-day" : $"/app/tickets/{Uri.EscapeDataString(n.TicketKey)}");
}

/// <summary>
/// Signed unsubscribe links (no sign-in): org, user, target (a kind, or "Digest"), expiry, HMAC-SHA256.
/// Key: Notifications:UnsubscribeKey, else derived from the database connection string (already a secret in both API and worker).
/// </summary>
public static class UnsubscribeTokens
{
    /// <summary>How long a link works.</summary>
    public static readonly TimeSpan Lifetime = TimeSpan.FromDays(60);

    /// <summary>The full unsubscribe URL for one setting.</summary>
    /// <param name="config">App configuration.</param>
    /// <param name="orgId">The org.</param>
    /// <param name="userId">The user.</param>
    /// <param name="target">A kind name, or "Digest".</param>
    public static string Link(IConfiguration config, Guid orgId, Guid userId, string target) =>
        $"{AppUrls.Base(config)}/app/unsubscribe?token={Create(config, orgId, userId, target, DateTimeOffset.UtcNow.Add(Lifetime))}";

    /// <summary>A token.</summary>
    /// <param name="config">App configuration.</param>
    /// <param name="orgId">The org.</param>
    /// <param name="userId">The user.</param>
    /// <param name="target">A kind name, or "Digest".</param>
    /// <param name="expires">When it stops working.</param>
    public static string Create(IConfiguration config, Guid orgId, Guid userId, string target, DateTimeOffset expires)
    {
        var payload = $"{orgId:N}.{userId:N}.{target}.{expires.ToUnixTimeSeconds()}";
        return $"{payload}.{Sign(config, payload)}";
    }

    /// <summary>The token's org, user and target, or null when it is forged, malformed or expired.</summary>
    /// <param name="config">App configuration.</param>
    /// <param name="token">The token from the link.</param>
    /// <param name="now">The current instant.</param>
    public static (Guid OrgId, Guid UserId, string Target)? Read(IConfiguration config, string? token, DateTimeOffset now)
    {
        var parts = token?.Split('.');
        if (parts is not { Length: 5 } || !long.TryParse(parts[3], out var exp))
        {
            return null;
        }

        var expected = Encoding.ASCII.GetBytes(Sign(config, string.Join('.', parts[..4])));
        return CryptographicOperations.FixedTimeEquals(expected, Encoding.ASCII.GetBytes(parts[4]))
            && DateTimeOffset.FromUnixTimeSeconds(exp) > now && Guid.TryParse(parts[0], out var org) && Guid.TryParse(parts[1], out var user)
            ? (org, user, parts[2]) : null;
    }

    /// <summary>Base64url HMAC of the payload.</summary>
    private static string Sign(IConfiguration config, string payload)
    {
        var secret = config["Notifications:UnsubscribeKey"] ?? config.GetConnectionString("Db") ?? throw new InvalidOperationException("No key for unsubscribe links.");
        var key = SHA256.HashData(Encoding.UTF8.GetBytes("unsubscribe:" + secret));
        return Convert.ToBase64String(HMACSHA256.HashData(key, Encoding.UTF8.GetBytes(payload))).TrimEnd('=').Replace('+', '-').Replace('/', '_');
    }
}

/// <summary>The user's time zone and working days from their settings row (defaults otherwise).</summary>
internal sealed class UserClock(NotificationsDbContext db) : IUserClock
{
    /// <summary>Time zone and working weekdays.</summary>
    /// <param name="userId">The user.</param>
    /// <param name="ct">Cancels the lookup.</param>
    public async Task<(string TimeZone, IReadOnlyList<DayOfWeek> WorkingDays)> GetAsync(Guid userId, CancellationToken ct)
    {
        var s = await db.Settings.AsNoTracking().FirstOrDefaultAsync(x => x.UserId == userId, ct);
        return (s?.TimeZone ?? NotificationPrefs.DefaultTimeZone, (s?.WorkingDays ?? [1, 2, 3, 4, 5]).Select(d => (DayOfWeek)d).ToList());
    }
}

/// <summary>
/// The daily digest (FR-10): every hour, users whose local time has passed the digest hour on a working day, who got no digest today
/// and have events waiting, get one email with those events. Claiming the day on the settings row makes it once per user per day.
/// </summary>
public sealed class DigestJob(IServiceProvider services) : IHourlyJob
{
    /// <summary>One pass.</summary>
    /// <param name="now">The current instant.</param>
    /// <param name="ct">Cancels the pass.</param>
    public async Task RunAsync(DateTimeOffset now, CancellationToken ct)
    {
        List<(Guid OrgId, Guid UserId)> waiting;
        await using (var scope = services.CreateAsyncScope())
        {
            waiting = (await scope.ServiceProvider.GetRequiredService<NotificationsDbContext>().Notifications.IgnoreQueryFilters()
                .Where(n => n.DigestPending && n.CreatedAt <= now).Select(n => new { n.OrgId, n.UserId }).Distinct().ToListAsync(ct))
                .Select(x => (x.OrgId, x.UserId)).ToList();
        }

        foreach (var (orgId, userId) in waiting)
        {
            await using var scope = services.CreateAsyncScope();
            using var asOrg = scope.ServiceProvider.GetRequiredService<TenantContext>().Use(orgId);
            var db = scope.ServiceProvider.GetRequiredService<NotificationsDbContext>();
            var hour = scope.ServiceProvider.GetRequiredService<IOptions<NotificationRules>>().Value.DigestHour;
            var settings = await db.Settings.FirstOrDefaultAsync(s => s.UserId == userId, ct);
            var zone = TimeZoneInfo.TryFindSystemTimeZoneById(settings?.TimeZone ?? NotificationPrefs.DefaultTimeZone, out var tz) ? tz : TimeZoneInfo.Utc;
            var local = TimeZoneInfo.ConvertTime(now, zone);
            var today = DateOnly.FromDateTime(local.DateTime);
            if (local.Hour < hour || !(settings?.WorkingDays ?? [1, 2, 3, 4, 5]).Contains((int)local.DayOfWeek) || settings?.LastDigestOn == today)
            {
                continue;
            }

            // Claim today first: a second worker (or a retry) finds it taken and sends nothing.
            if (settings is null)
            {
                db.Settings.Add(new NotificationSettings { UserId = userId, LastDigestOn = today });
                try
                {
                    await db.SaveChangesAsync(ct);
                }
                catch (DbUpdateException)
                {
                    continue;
                }
            }
            else if (await db.Settings.Where(s => s.UserId == userId && (s.LastDigestOn == null || s.LastDigestOn != today))
                .ExecuteUpdateAsync(u => u.SetProperty(s => s.LastDigestOn, today), ct) == 0)
            {
                continue;
            }

            var items = await db.Notifications.Where(n => n.UserId == userId && n.DigestPending && n.CreatedAt <= now).OrderBy(n => n.CreatedAt).Take(200).ToListAsync(ct);
            var config = scope.ServiceProvider.GetRequiredService<IConfiguration>();
            if (items.Count > 0 && await scope.ServiceProvider.GetRequiredService<IOrgsApi>().GetMemberAsync(userId, ct) is { } member)
            {
                var lines = string.Join("\n\n", items.Select(n => $"• {NotificationDelivery.Line(n)}\n  {AppUrls.Base(config)}{NotificationDelivery.PathOf(n)}"));
                await scope.ServiceProvider.GetRequiredService<IEmailSender>().SendAsync(member.Email, $"Your daily digest: {items.Count} update{(items.Count == 1 ? "" : "s")}",
                    $"Hi {member.Name},\n\nHere is what happened since your last digest.\n\n{lines}\n\nChoose what goes in your digest: {AppUrls.Base(config)}/app/profile#notifications\n" +
                    $"Stop digest emails: {UnsubscribeTokens.Link(config, orgId, userId, "Digest")}\n", EmailPriority.Digest, ct);
            }

            var ids = items.Select(n => n.Id).ToList();
            await db.Notifications.Where(n => ids.Contains(n.Id)).ExecuteUpdateAsync(u => u.SetProperty(n => n.DigestPending, false), ct);
        }
    }
}
