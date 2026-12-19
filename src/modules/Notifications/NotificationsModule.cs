using Comments.Domain;
using Microsoft.AspNetCore.SignalR;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Notifications.Domain;
using Notifications.Infrastructure;
using Npgsql;
using Orgs.Application;
using Platform;
using Tickets.Domain;

namespace Notifications;

public static class NotificationsModule
{
    /// <summary>Tables and outbox handlers (API and worker).</summary>
    /// <param name="services">The DI container to add to.</param>
    /// <param name="connectionString">PostgreSQL connection string.</param>
    public static IServiceCollection AddNotificationsModule(this IServiceCollection services, string connectionString)
    {
        services.AddDbContext<NotificationsDbContext>(o => o.UseNpgsql(connectionString,
            n => n.MigrationsHistoryTable("__ef_migrations", NotificationsDbContext.SchemaName)));
        services.AddScoped<ModuleDbContext>(sp => sp.GetRequiredService<NotificationsDbContext>());
        services.AddScoped<IPersonalData, Notifications.Infrastructure.NotificationsPersonalData>();
        services.AddScoped<IUnreadMentions, Notifications.Infrastructure.UnreadMentions>();
        services.AddOutboxHandler<CommentAdded, NotificationWriter>();
        services.AddOutboxHandler<TicketAssigned, NotificationWriter>();
        services.AddOutboxHandler<TicketBlocked, NotificationWriter>();
        return services;
    }

    /// <summary>API only: SignalR hub plus the LISTEN loop that forwards worker pings to open tabs.</summary>
    /// <param name="services">The DI container to add to.</param>
    /// <param name="connectionString">PostgreSQL connection string.</param>
    public static IServiceCollection AddNotificationsRealtime(this IServiceCollection services, string connectionString)
    {
        services.AddSignalR();
        services.AddHostedService(sp => new PushListener(connectionString, sp.GetRequiredService<IHubContext<NotificationsHub>>(), sp.GetRequiredService<ILogger<PushListener>>()));
        return services;
    }
}

/// <summary>Server → client only: "notification" tells the tab to refresh its bell. Users are addressed by their user id claim.</summary>
[Microsoft.AspNetCore.Authorization.Authorize]
public sealed class NotificationsHub : Hub;

/// <summary>Turns comment and assignment events into notifications; mentions also get an email (beta: mentions only).</summary>
internal sealed class NotificationWriter(NotificationsDbContext db, IOrgsApi orgs, IEmailSender email, IConfiguration config)
    : IOutboxHandler<CommentAdded>, IOutboxHandler<TicketAssigned>, IOutboxHandler<TicketBlocked>
{
    /// <summary>Notifies and emails each mentioned person (not the author).</summary>
    /// <param name="m">The comment event.</param>
    /// <param name="messageId">Outbox message id (used to skip replays).</param>
    /// <param name="ct">Cancels the request.</param>
    public async Task HandleAsync(CommentAdded m, Guid messageId, CancellationToken ct)
    {
        foreach (var userId in m.Mentioned.Where(u => u != m.AuthorUserId))
        {
            if (await AddAsync(new Notification
            {
                UserId = userId, Kind = NotificationKind.Mention, SourceId = messageId, TicketId = m.TicketId,
                TicketKey = m.TicketKey, TicketTitle = m.TicketTitle, ActorName = m.AuthorName, Text = m.Excerpt, CreatedAt = m.At,
            }, ct) && await orgs.GetMemberAsync(userId, ct) is { } member)
            {
                var link = $"{AppUrls.Base(config)}/app/tickets/{Uri.EscapeDataString(m.TicketKey)}";
                await email.SendAsync(member.Email, $"{m.AuthorName} mentioned you on {m.TicketKey}",
                    $"Hi {member.Name},\n\n{m.AuthorName} mentioned you on {m.TicketKey} {m.TicketTitle}:\n\n“{m.Excerpt}”\n\nOpen the ticket: {link}\n", ct);
            }
        }
    }

    /// <summary>Notifies the new assignee.</summary>
    /// <param name="m">The assignment event.</param>
    /// <param name="messageId">Outbox message id (used to skip replays).</param>
    /// <param name="ct">Cancels the request.</param>
    public async Task HandleAsync(TicketAssigned m, Guid messageId, CancellationToken ct) =>
        await AddAsync(new Notification
        {
            UserId = m.AssigneeUserId, Kind = NotificationKind.Assigned, SourceId = messageId, TicketId = m.TicketId,
            TicketKey = m.Key, TicketTitle = m.Title, ActorName = m.ActorName, CreatedAt = m.At,
        }, ct);

    /// <summary>Notifies the assignee when someone else blocks their ticket.</summary>
    /// <param name="m">The blocked event.</param>
    /// <param name="messageId">Outbox message id (used to skip replays).</param>
    /// <param name="ct">Cancels the request.</param>
    public async Task HandleAsync(TicketBlocked m, Guid messageId, CancellationToken ct)
    {
        if (m.AssigneeUserId is { } assignee && assignee != m.ActorUserId)
        {
            await AddAsync(new Notification
            {
                UserId = assignee, Kind = NotificationKind.Blocked, SourceId = messageId, TicketId = m.TicketId,
                TicketKey = m.Key, TicketTitle = m.Title, ActorName = m.ActorName, Text = m.Reason.Length > 140 ? m.Reason[..140] + "…" : m.Reason, CreatedAt = m.At,
            }, ct);
        }
    }

    /// <summary>False if this event already made this notification (outbox replay): no second email.</summary>
    /// <param name="n">The notification to save.</param>
    /// <param name="ct">Cancels the request.</param>
    private async Task<bool> AddAsync(Notification n, CancellationToken ct)
    {
        if (await db.Notifications.AnyAsync(x => x.SourceId == n.SourceId && x.UserId == n.UserId, ct))
        {
            return false;
        }

        db.Notifications.Add(n);
        await db.SaveChangesAsync(ct);
        await db.PingAsync(n.UserId, ct);
        return true;
    }
}

/// <summary>LISTENs on the notify channel and pings the user's tabs. Reconnects after a dropped connection.</summary>
internal sealed partial class PushListener(string connectionString, IHubContext<NotificationsHub> hub, ILogger<PushListener> log) : BackgroundService
{
    /// <summary>Listens until the host stops, reconnecting after 5 s on errors.</summary>
    /// <param name="stoppingToken">Signals host shutdown.</param>
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                await using var conn = new NpgsqlConnection(connectionString);
                await conn.OpenAsync(stoppingToken);
                conn.Notification += (_, e) => _ = hub.Clients.User(e.Payload).SendAsync("notification", CancellationToken.None);
                await using (var listen = new NpgsqlCommand($"LISTEN {NotificationsDbContext.Channel}", conn))
                {
                    await listen.ExecuteNonQueryAsync(stoppingToken);
                }

                while (!stoppingToken.IsCancellationRequested)
                {
                    await conn.WaitAsync(stoppingToken);
                }
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                LogDropped(ex);
                await Task.Delay(TimeSpan.FromSeconds(5), stoppingToken);
            }
        }
    }

    /// <summary>Logs a dropped LISTEN connection.</summary>
    /// <param name="ex">The error.</param>
    [LoggerMessage(LogLevel.Warning, "Notification LISTEN dropped; retrying in 5 s")]
    private partial void LogDropped(Exception ex);
}
