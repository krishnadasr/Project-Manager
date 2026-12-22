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
        services.AddOutboxHandler<TicketStatusChanged, NotificationWriter>();
        services.AddOutboxHandler<TicketEscalated, NotificationWriter>();
        services.AddOutboxHandler<TicketDueReminder, NotificationWriter>();
        services.AddOutboxHandler<QaFailed, NotificationWriter>();
        services.AddOutboxHandler<TestRunAssigned, NotificationWriter>();
        services.AddOutboxHandler<StandupPosted, NotificationWriter>();
        services.AddOptions<NotificationRules>().BindConfiguration("Notifications");
        services.AddScoped<IUserClock, Notifications.Infrastructure.UserClock>();
        services.AddScoped<NotificationDelivery>();
        services.AddSingleton<IHourlyJob, DigestJob>();
        // Every email goes through the rate-limited queue (ACS managed domain: 5/min, 10/h).
        services.AddScoped<IEmailSender, QueuedEmailSender>();
        services.AddScoped<IEmailQueueStats, EmailQueueStatsReader>();
        services.AddOptions<EmailQueueOptions>().BindConfiguration("Email:Queue");
        return services;
    }

    /// <summary>Where background work runs (worker, or the API with Outbox:RunInApi): the loop that sends queued email.</summary>
    /// <param name="services">The DI container to add to.</param>
    public static IServiceCollection AddEmailQueueSender(this IServiceCollection services) => services.AddHostedService<EmailQueueSender>();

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

/// <summary>Turns ticket, comment, QA and standup events into notifications; <see cref="NotificationDelivery"/> applies each user's preferences.</summary>
internal sealed class NotificationWriter(NotificationDelivery delivery)
    : IOutboxHandler<CommentAdded>, IOutboxHandler<TicketAssigned>, IOutboxHandler<TicketBlocked>, IOutboxHandler<TicketStatusChanged>,
      IOutboxHandler<TicketEscalated>, IOutboxHandler<TicketDueReminder>, IOutboxHandler<QaFailed>, IOutboxHandler<TestRunAssigned>, IOutboxHandler<StandupPosted>
{
    /// <summary>Each mentioned person (not the author).</summary>
    public Task HandleAsync(CommentAdded m, Guid messageId, CancellationToken ct) =>
        delivery.DeliverAsync(m.Mentioned.Where(u => u != m.AuthorUserId), u => new Notification
        {
            UserId = u, Kind = NotificationKind.Mention, SourceId = messageId, TicketId = m.TicketId,
            TicketKey = m.TicketKey, TicketTitle = m.TicketTitle, ActorName = m.AuthorName, Text = m.Excerpt, CreatedAt = m.At,
        }, ct);

    /// <summary>The new assignee.</summary>
    public Task HandleAsync(TicketAssigned m, Guid messageId, CancellationToken ct) =>
        delivery.DeliverAsync([m.AssigneeUserId], u => new Notification
        {
            UserId = u, Kind = NotificationKind.Assigned, SourceId = messageId, TicketId = m.TicketId,
            TicketKey = m.Key, TicketTitle = m.Title, ActorName = m.ActorName, CreatedAt = m.At,
        }, ct);

    /// <summary>The assignee, when someone else blocks their ticket.</summary>
    public Task HandleAsync(TicketBlocked m, Guid messageId, CancellationToken ct) =>
        delivery.DeliverAsync(m.AssigneeUserId is { } a && a != m.ActorUserId ? [a] : [], u => new Notification
        {
            UserId = u, Kind = NotificationKind.Blocked, SourceId = messageId, TicketId = m.TicketId,
            TicketKey = m.Key, TicketTitle = m.Title, ActorName = m.ActorName, Text = Cut(m.Reason), CreatedAt = m.At,
        }, ct);

    /// <summary>Watchers and the assignee (one each).</summary>
    public Task HandleAsync(TicketStatusChanged m, Guid messageId, CancellationToken ct) =>
        delivery.DeliverAsync(m.Recipients, u => new Notification
        {
            UserId = u, Kind = NotificationKind.StatusChanged, SourceId = messageId, TicketId = m.TicketId,
            TicketKey = m.Key, TicketTitle = m.Title, ActorName = m.ActorName, Text = Cut(m.To), CreatedAt = m.At,
        }, ct);

    /// <summary>Team Leads (level 1) or PMs (level 2).</summary>
    public Task HandleAsync(TicketEscalated m, Guid messageId, CancellationToken ct) =>
        delivery.DeliverAsync(m.Recipients, u => new Notification
        {
            UserId = u, Kind = NotificationKind.Escalated, SourceId = messageId, TicketId = m.TicketId,
            TicketKey = m.Key, TicketTitle = m.Title, ActorName = $"Escalation level {m.Level}", Text = Cut(m.Reason), CreatedAt = m.At,
        }, ct);

    /// <summary>The assignee.</summary>
    public Task HandleAsync(TicketDueReminder m, Guid messageId, CancellationToken ct) =>
        delivery.DeliverAsync([m.AssigneeUserId], u => new Notification
        {
            UserId = u, Kind = m.Overdue ? NotificationKind.Overdue : NotificationKind.DueSoon, SourceId = messageId, TicketId = m.TicketId,
            TicketKey = m.Key, TicketTitle = m.Title, ActorName = "Reminder", Text = $"Due {m.DueDate:ddd d MMM}", CreatedAt = m.At,
        }, ct);

    /// <summary>The ticket's assignee.</summary>
    public Task HandleAsync(QaFailed m, Guid messageId, CancellationToken ct) =>
        delivery.DeliverAsync([m.AssigneeUserId], u => new Notification
        {
            UserId = u, Kind = NotificationKind.QaFailed, SourceId = messageId, TicketId = m.TicketId,
            TicketKey = m.Key, TicketTitle = m.Title, ActorName = m.ActorName, Text = Cut(m.Note), CreatedAt = m.At,
        }, ct);

    /// <summary>The run's assignee.</summary>
    public Task HandleAsync(TestRunAssigned m, Guid messageId, CancellationToken ct) =>
        delivery.DeliverAsync([m.AssigneeUserId], u => new Notification
        {
            UserId = u, Kind = NotificationKind.RunAssigned, SourceId = messageId, TicketId = m.RunId,
            TicketKey = m.ProjectKey, TicketTitle = Cut(m.Name)!, ActorName = m.ActorName, CreatedAt = m.At, Path = $"/app/projects/{m.ProjectId}/qa/runs/{m.RunId}",
        }, ct);

    /// <summary>The poster's Team Leads and PMs (digest only).</summary>
    public Task HandleAsync(StandupPosted m, Guid messageId, CancellationToken ct) =>
        delivery.DeliverAsync(m.Leads, u => new Notification
        {
            UserId = u, Kind = NotificationKind.Standup, SourceId = messageId, TicketId = m.UpdateId,
            TicketKey = "", TicketTitle = $"{m.Day:ddd d MMM}", ActorName = m.UserName, Text = Cut(m.Summary), CreatedAt = m.At,
        }, ct);

    /// <summary>Fits text into the 300-character column.</summary>
    private static string? Cut(string? s) => s is { Length: > 280 } ? s[..280] + "…" : s;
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
