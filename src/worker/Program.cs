using Comments;
using Notifications;
using Orgs;
using Platform;
using Projects;
using Tickets;

// Host builder: configuration, services and logging.
var builder = Host.CreateApplicationBuilder(args);
// PostgreSQL connection string shared by every module.
var db = builder.Configuration.GetConnectionString("Db")
    ?? throw new InvalidOperationException("ConnectionStrings:Db is missing (user-secrets or Key Vault).");

// Module services expect it; outside a request it simply has no user.
builder.Services.AddHttpContextAccessor();
builder.Services.AddPlatform();
builder.Services.AddOrgsModule(db);
builder.Services.AddProjectsModule(db);
builder.Services.AddTicketsModule(db);
builder.Services.AddCommentsModule(db);
builder.Services.AddNotificationsModule(db);
builder.Services.AddHostedService<OutboxWorker>();

await builder.Build().RunAsync();

internal sealed partial class OutboxWorker(IServiceProvider services, ILogger<OutboxWorker> log) : BackgroundService
{
    /// <summary>Pause between outbox polls when there is nothing to do.</summary>
    private static readonly TimeSpan Idle = TimeSpan.FromSeconds(2);

    /// <summary>Drains every outbox, then waits 2 s, until the host stops.</summary>
    /// <param name="stoppingToken">Signals host shutdown.</param>
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                var handled = await OutboxProcessor.DrainAsync(services, stoppingToken);
                if (handled > 0)
                {
                    LogProcessed(handled);
                }
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                LogFailed(ex);
            }

            await Task.Delay(Idle, stoppingToken);
        }
    }

    /// <summary>Logs how many messages a drain handled.</summary>
    /// <param name="count">Messages processed.</param>
    [LoggerMessage(LogLevel.Information, "Outbox: processed {Count} messages")]
    private partial void LogProcessed(int count);

    /// <summary>Logs a failed poll (the loop keeps going).</summary>
    /// <param name="ex">The error.</param>
    [LoggerMessage(LogLevel.Error, "Outbox poll failed")]
    private partial void LogFailed(Exception ex);
}
