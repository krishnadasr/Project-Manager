using Files.Domain;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Platform;

namespace Files.Infrastructure;

/// <summary>Removes blobs nobody can reach: uploads never confirmed after 24 h, and trash older than 30 days with no links, and project exports after 24 h.</summary>
public static class FileCleanup
{
    /// <summary>How long an upload may stay unconfirmed.</summary>
    public static readonly TimeSpan PendingFor = TimeSpan.FromHours(24);
    /// <summary>How long the trash keeps a file (FR-17.1).</summary>
    public static readonly TimeSpan TrashFor = TimeSpan.FromDays(30);

    /// <summary>One pass over every org (query filters off; deletes bypass the tenant guard on purpose). Returns files removed.</summary>
    /// <param name="services">Root service provider.</param>
    /// <param name="now">The current time (tests pass their own).</param>
    /// <param name="ct">Cancels the pass.</param>
    public static async Task<int> RunAsync(IServiceProvider services, DateTimeOffset now, CancellationToken ct = default)
    {
        await using var scope = services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<FilesDbContext>();
        var store = scope.ServiceProvider.GetRequiredService<IFileStore>();
        var pendingBefore = now - PendingFor;
        var trashBefore = now - TrashFor;
        var stale = await db.Files.IgnoreQueryFilters()
            .Where(f => (f.ConfirmedAt == null && f.CreatedAt < pendingBefore)
                || (f.DeletedAt != null && f.DeletedAt < trashBefore && !db.Links.IgnoreQueryFilters().Any(l => l.FileId == f.Id)))
            .Take(500).ToListAsync(ct);

        foreach (var f in stale)
        {
            await store.DeleteAsync(f.BlobPath, ct);
        }

        var exportsBefore = now - ProjectExport.KeptFor;
        foreach (var e in await db.Exports.IgnoreQueryFilters().Where(e => e.CreatedAt < exportsBefore).Take(500).ToListAsync(ct))
        {
            await store.DeleteAsync(e.BlobPath, ct);
            await db.Exports.IgnoreQueryFilters().Where(x => x.Id == e.Id).ExecuteDeleteAsync(ct);
        }

        var ids = stale.Select(f => f.Id).ToList();
        await db.Links.IgnoreQueryFilters().Where(l => ids.Contains(l.FileId)).ExecuteDeleteAsync(ct);
        await db.Files.IgnoreQueryFilters().Where(f => ids.Contains(f.Id)).ExecuteDeleteAsync(ct);
        return ids.Count;
    }
}

/// <summary>Runs <see cref="FileCleanup"/> every hour, next to the outbox worker (worker host, or the API in the single-container beta).</summary>
public sealed partial class FileCleanupWorker(IServiceProvider services, ILogger<FileCleanupWorker> log) : BackgroundService
{
    /// <summary>Cleans up once an hour until the host stops.</summary>
    /// <param name="stoppingToken">Signals host shutdown.</param>
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                if (await FileCleanup.RunAsync(services, DateTimeOffset.UtcNow, stoppingToken) is > 0 and var n)
                {
                    LogRemoved(n);
                }
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                LogFailed(ex);
            }

            await Task.Delay(TimeSpan.FromHours(1), stoppingToken);
        }
    }

    [LoggerMessage(LogLevel.Information, "File cleanup: removed {Count} files")]
    private partial void LogRemoved(int count);

    [LoggerMessage(LogLevel.Error, "File cleanup failed")]
    private partial void LogFailed(Exception ex);
}

/// <summary>Creates the container and its CORS rule once at startup; a storage outage only logs, the app still starts.</summary>
internal sealed partial class FileStorePreparer(IFileStore store, IConfiguration config, ILogger<FileStorePreparer> log) : BackgroundService
{
    /// <summary>Prepares the store once.</summary>
    /// <param name="stoppingToken">Signals host shutdown.</param>
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        try
        {
            await store.PrepareAsync(AppUrls.Base(config), stoppingToken);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            LogFailed(ex);
        }
    }

    [LoggerMessage(LogLevel.Warning, "File storage could not be prepared (container/CORS); uploads may fail until it is reachable")]
    private partial void LogFailed(Exception ex);
}
