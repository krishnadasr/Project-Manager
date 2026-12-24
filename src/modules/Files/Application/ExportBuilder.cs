using System.Text.Json;
using System.Text.Json.Serialization;
using Files.Domain;
using Files.Infrastructure;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Orgs.Application;
using Platform;
using Tickets.Application;

namespace Files.Application;

/// <summary>Builds an export in the worker, stores it and emails the person who asked.</summary>
internal sealed class ExportBuilder(
    FilesDbContext db, IFileStore store, ITicketsApi tickets, IEnumerable<IProjectExportPart> parts, IOrgsApi orgs, IEmailSender email, IConfiguration config, TimeProvider time)
    : IOutboxHandler<ExportRequested>
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web) { WriteIndented = true, Converters = { new JsonStringEnumConverter() } };

    /// <summary>Builds the file unless a replayed message finds it ready.</summary>
    /// <param name="message">The event.</param>
    /// <param name="messageId">Outbox message id.</param>
    /// <param name="ct">Cancels the handler.</param>
    public async Task HandleAsync(ExportRequested message, Guid messageId, CancellationToken ct)
    {
        var e = await db.Exports.FirstOrDefaultAsync(x => x.Id == message.ExportId, ct);
        if (e is null || e.ReadyAt is not null)
        {
            return;
        }

        // A temporary file, so a large project never sits in the worker's memory.
        await using var data = new FileStream(Path.GetTempFileName(), FileMode.Open, FileAccess.ReadWrite, FileShare.None, 81920, FileOptions.Asynchronous | FileOptions.DeleteOnClose);
        if (e.Format == ExportFormat.Csv)
        {
            await tickets.ExportCsvAsync(e.ProjectId, data, ct);
        }
        else
        {
            var all = new Dictionary<string, object> { ["exportedAt"] = time.GetUtcNow() };
            foreach (var part in parts)
            {
                all[part.Section] = await part.ExportAsync(e.ProjectId, ct);
            }

            await JsonSerializer.SerializeAsync(data, all, Json, ct);
        }

        data.Position = 0;
        await store.WriteAsync(e.BlobPath, data, e.Format == ExportFormat.Csv ? "text/csv; charset=utf-8" : "application/json", ct);
        e.ReadyAt = time.GetUtcNow();
        await db.SaveChangesAsync(ct);
        if (await orgs.GetMemberAsync(e.UserId, ct) is { } person)
        {
            await email.SendAsync(person.Email, $"Your {Brand.Name} export is ready",
                $"Your export {e.FileName} is ready.\n\nDownload it here (sign-in needed): {AppUrls.Base(config)}/app/projects/{e.ProjectId}/settings/data\n\nThe download works until {e.CreatedAt + ProjectExport.KeptFor:d MMM yyyy, HH:mm} UTC.", ct);
        }
    }
}

/// <summary>Files' part of the JSON export: folders, files and what they are linked to.</summary>
internal sealed class FilesExport(FilesDbContext db) : IProjectExportPart
{
    /// <inheritdoc />
    public string Section => "drive";

    /// <inheritdoc />
    public async Task<object> ExportAsync(Guid projectId, CancellationToken ct) => new
    {
        Folders = await db.Folders.AsNoTracking().Where(f => f.ProjectId == projectId).ToListAsync(ct),
        Files = await db.Files.Where(f => f.ProjectId == projectId && f.ConfirmedAt != null && f.DeletedAt == null)
            .Select(f => new { f.Id, f.Name, f.ContentType, f.Size, f.FolderId, f.UploadedByName, f.CreatedAt }).ToListAsync(ct),
        Links = await db.Links.Where(l => l.ProjectId == projectId).Select(l => new { l.FileId, l.TicketId, l.CommentId }).ToListAsync(ct),
    };
}
