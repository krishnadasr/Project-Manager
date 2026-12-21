using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace Platform;

/// <summary>A user's time zone and working days. Notifications stores them (from the browser); Tickets reads them for reminders and standups.</summary>
public interface IUserClock
{
    /// <summary>The user's IANA time zone and working weekdays (defaults when they never set any).</summary>
    /// <param name="userId">The user.</param>
    /// <param name="ct">Cancels the lookup.</param>
    Task<(string TimeZone, IReadOnlyList<DayOfWeek> WorkingDays)> GetAsync(Guid userId, CancellationToken ct);
}

/// <summary>Work the worker runs once an hour (escalations, reminders, digests). Must be idempotent: a missed or doubled hour changes nothing.</summary>
public interface IHourlyJob
{
    /// <summary>One pass at <paramref name="now"/> (tests pass any instant).</summary>
    /// <param name="now">The current instant.</param>
    /// <param name="ct">Cancels the pass.</param>
    Task RunAsync(DateTimeOffset now, CancellationToken ct);
}

/// <summary>Runs every <see cref="IHourlyJob"/> at start and then every hour; one failing job doesn't stop the others.</summary>
public sealed partial class HourlyJobsWorker(IEnumerable<IHourlyJob> jobs, TimeProvider time, ILogger<HourlyJobsWorker> log) : BackgroundService
{
    /// <summary>Loops until the host stops.</summary>
    /// <param name="stoppingToken">Signals host shutdown.</param>
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        while (!stoppingToken.IsCancellationRequested)
        {
            foreach (var job in jobs)
            {
                try
                {
                    await job.RunAsync(time.GetUtcNow(), stoppingToken);
                }
                catch (Exception ex) when (ex is not OperationCanceledException)
                {
                    LogFailed(ex, job.GetType().Name);
                }
            }

            await Task.Delay(TimeSpan.FromHours(1), stoppingToken);
        }
    }

    [LoggerMessage(LogLevel.Error, "Hourly job {Job} failed")]
    private partial void LogFailed(Exception ex, string job);
}
