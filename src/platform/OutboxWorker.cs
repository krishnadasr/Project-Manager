using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace Platform;

/// <summary>Polls every module outbox. Runs in the worker host, or inside the API for the single-container beta (Outbox:RunInApi).</summary>
public sealed partial class OutboxWorker(IServiceProvider services, ILogger<OutboxWorker> log) : BackgroundService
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
