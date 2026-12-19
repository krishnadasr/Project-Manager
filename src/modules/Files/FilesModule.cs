using Files.Infrastructure;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Platform;
using Projects.Domain;

namespace Files;

public static class FilesModule
{
    /// <summary>Registers the Files DbContext, the blob store (unless a test registered its own) and the project-deleted handler.</summary>
    /// <param name="services">The DI container to add to.</param>
    /// <param name="connectionString">PostgreSQL connection string.</param>
    public static IServiceCollection AddFilesModule(this IServiceCollection services, string connectionString)
    {
        services.AddDbContext<FilesDbContext>(o => o.UseNpgsql(connectionString,
            n => n.MigrationsHistoryTable("__ef_migrations", FilesDbContext.SchemaName)));
        services.AddScoped<ModuleDbContext>(sp => sp.GetRequiredService<FilesDbContext>());
        services.AddScoped<IPersonalData, Files.Infrastructure.FilesPersonalData>();
        services.TryAddSingleton<IFileStore, AzureBlobFileStore>();
        services.AddHostedService<FileStorePreparer>();
        services.AddOutboxHandler<ProjectDeleted, DeleteProjectFiles>();
        return services;
    }

    /// <summary>Origin of the blob endpoint from Storage:ConnectionString (e.g. https://acct.blob.core.windows.net), for the CSP; null when not set.</summary>
    /// <param name="config">App configuration.</param>
    public static string? StorageOrigin(Microsoft.Extensions.Configuration.IConfiguration config) =>
        config["Storage:ConnectionString"] is { Length: > 0 } cs
            ? new Azure.Storage.Blobs.BlobServiceClient(cs).Uri.GetLeftPart(UriPartial.Authority)
            : null;
}

internal sealed class DeleteProjectFiles(FilesDbContext db, IFileStore store) : IOutboxHandler<ProjectDeleted>
{
    /// <summary>Deletes every blob, file, link and folder of a deleted project.</summary>
    /// <param name="message">The event payload.</param>
    /// <param name="messageId">Outbox message id (a replay finds nothing left).</param>
    /// <param name="ct">Cancels the request.</param>
    public async Task HandleAsync(ProjectDeleted message, Guid messageId, CancellationToken ct)
    {
        foreach (var f in await db.Files.Where(f => f.ProjectId == message.ProjectId).ToListAsync(ct))
        {
            await store.DeleteAsync(f.BlobPath, ct);
        }

        await db.Links.Where(l => l.ProjectId == message.ProjectId).ExecuteDeleteAsync(ct);
        await db.Files.Where(f => f.ProjectId == message.ProjectId).ExecuteDeleteAsync(ct);
        await db.Folders.Where(f => f.ProjectId == message.ProjectId).ExecuteDeleteAsync(ct);
    }
}
