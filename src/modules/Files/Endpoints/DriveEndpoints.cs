using Files.Domain;
using Files.Infrastructure;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Orgs.Application;
using Platform;
using Projects.Application;
using Tickets.Application;

namespace Files.Endpoints;

/// <summary>Ask to upload one file. With a ticket it is an attachment (Assets folder); otherwise it goes in <paramref name="FolderId"/>.</summary>
/// <param name="Name">File name from the browser (cleaned; never used in the blob path).</param>
/// <param name="Size">Size in bytes (checked against the blob on confirm).</param>
/// <param name="FolderId">Drive folder; null = top level.</param>
/// <param name="TicketId">Ticket to attach to.</param>
/// <param name="CommentId">Comment on that ticket the file belongs to.</param>
public sealed record UploadRequest(string? Name, long Size, Guid? FolderId, Guid? TicketId, Guid? CommentId);

/// <summary>Rename and/or move a file or folder. <paramref name="ToRoot"/> moves it to the top level.</summary>
/// <param name="Name">New name; null keeps it.</param>
/// <param name="FolderId">New parent folder; null keeps it.</param>
/// <param name="ToRoot">True to move to the top level.</param>
public sealed record MoveRequest(string? Name, Guid? FolderId, bool ToRoot = false);

/// <summary>New folder. A dated folder is named "{today in the project's time zone} {Name}".</summary>
/// <param name="Name">Folder name (or the title after the date).</param>
/// <param name="ParentId">Parent folder; null = top level.</param>
/// <param name="Dated">True for a dated folder (FR-17.2).</param>
public sealed record FolderRequest(string? Name, Guid? ParentId, bool Dated = false);

/// <summary>A ticket a file is used in.</summary>
/// <param name="TicketId">The ticket.</param>
/// <param name="Key">Ticket key, e.g. MA-142.</param>
/// <param name="Title">Ticket title.</param>
/// <param name="CommentId">The comment it is attached to, if any.</param>
public sealed record UsedIn(Guid TicketId, string Key, string Title, Guid? CommentId);

/// <summary>A Drive file to attach to a ticket (FR-17.5).</summary>
/// <param name="FileId">The file.</param>
public sealed record LinkFileRequest(Guid FileId);

/// <summary>
/// FR-17 Project Drive and FR-4/FR-6 attachments. Bytes go browser ↔ Blob with 5-minute single-blob links; this API only checks
/// permissions, signs and confirms. View = project view; upload = file.upload; rename/move/delete = the uploader or file.delete.any.
/// </summary>
public static class DriveEndpoints
{
    /// <summary>How long an upload or download link works.</summary>
    public static readonly TimeSpan LinkLife = TimeSpan.FromMinutes(5);

    /// <summary>Maps the Drive, attachment and storage-usage routes.</summary>
    /// <param name="app">The route builder.</param>
    public static void MapDriveEndpoints(this IEndpointRouteBuilder app)
    {
        var drive = app.MapGroup("/api/projects/{projectId:guid}/drive");
        drive.MapGet("/", List).RequireProjectPermission(Permissions.ProjectView);
        drive.MapPost("/uploads", Upload).RequireProjectPermission(Permissions.FileUpload);
        drive.MapPost("/files/{fileId:guid}/confirm", Confirm).RequireProjectPermission(Permissions.FileUpload);
        drive.MapGet("/files/{fileId:guid}/content", Content).RequireProjectPermission(Permissions.ProjectView);
        drive.MapPatch("/files/{fileId:guid}", MoveFile).RequireProjectPermission(Permissions.FileUpload);
        drive.MapDelete("/files/{fileId:guid}", DeleteFile).RequireProjectPermission(Permissions.FileUpload);
        drive.MapPost("/files/{fileId:guid}/restore", Restore).RequireProjectPermission(Permissions.FileUpload);
        drive.MapPost("/folders", CreateFolder).RequireProjectPermission(Permissions.FileUpload);
        drive.MapPatch("/folders/{folderId:guid}", MoveFolder).RequireProjectPermission(Permissions.FileUpload);
        drive.MapDelete("/folders/{folderId:guid}", DeleteFolder).RequireProjectPermission(Permissions.FileUpload);

        var attachments = app.MapGroup("/api/projects/{projectId:guid}/tickets/{ticketId:guid}/attachments");
        attachments.MapGet("/", Attachments).RequireProjectPermission(Permissions.ProjectView);
        attachments.MapDelete("/{fileId:guid}", Unlink).RequireProjectPermission(Permissions.TicketEdit);
        attachments.MapPost("/from-drive", LinkFromDrive).RequireProjectPermission(Permissions.TicketEdit);

        app.MapGet("/api/org/storage", Usage);
    }

    /// <summary>GET drive: every folder, every live and trashed file with its "Used in" tickets, and the org's storage use.</summary>
    /// <param name="projectId">The project.</param>
    /// <param name="http">The request (checked access).</param>
    /// <param name="db">The module database.</param>
    /// <param name="tickets">Tickets module API.</param>
    /// <param name="orgs">Orgs module API (plan).</param>
    /// <param name="ct">Cancels the request.</param>
    private static async Task<IResult> List(Guid projectId, HttpContext http, FilesDbContext db, ITicketsApi tickets, IOrgsApi orgs, CancellationToken ct)
    {
        var access = http.ProjectAccess();
        var folders = await db.Folders.Where(f => f.ProjectId == projectId).OrderBy(f => f.Name)
            .Select(f => new { f.Id, f.Name, f.ParentId, f.Kind, f.CreatedBy, f.CreatedAt }).ToListAsync(ct);
        // shortcut: the whole Drive in one answer (newest 2000 files); page by folder when projects hold more.
        var files = await db.Files.Where(f => f.ProjectId == projectId && f.ConfirmedAt != null)
            .OrderByDescending(f => f.CreatedAt).Take(2000).ToListAsync(ct);
        var usedIn = await UsedInAsync(db, tickets, access.Key, files.Select(f => f.Id).ToList(), ct);
        return Results.Ok(new
        {
            Folders = folders,
            Files = files.Select(f => View(f, usedIn)),
            Storage = await UsageAsync(db, orgs, ct),
        });
    }

    /// <summary>POST drive/uploads: checks name, type, size and quota, then returns a 5-minute create-only link. Nothing is stored when it refuses.</summary>
    /// <param name="projectId">The project.</param>
    /// <param name="req">Name, size and where it goes.</param>
    /// <param name="http">The request (checked access).</param>
    /// <param name="db">The module database.</param>
    /// <param name="store">The blob store.</param>
    /// <param name="tickets">Tickets module API.</param>
    /// <param name="orgs">Orgs module API (plan).</param>
    /// <param name="me">The signed-in user.</param>
    /// <param name="ct">Cancels the request.</param>
    private static async Task<IResult> Upload(
        Guid projectId, UploadRequest req, HttpContext http, FilesDbContext db, IFileStore store, ITicketsApi tickets, IOrgsApi orgs, ICurrentUser me, CancellationToken ct)
    {
        if (!store.IsReady)
        {
            return Results.Problem(statusCode: 503, title: "File uploads are not set up yet.");
        }

        var name = FileTypes.CleanName(req.Name);
        if (name.Length == 0)
        {
            return Invalid("name", "Give the file a name.");
        }

        if (FileTypes.IsBlocked(name))
        {
            return Invalid("name", "This type of file can't be uploaded (programs, scripts, web pages and SVG).");
        }

        if (req.Size <= 0)
        {
            return Invalid("size", "The file is empty.");
        }

        if (req.Size > Plans.MaxFileBytes)
        {
            return Results.Problem(statusCode: 413, title: $"Files can be up to {Plans.MaxFileBytes / 1024 / 1024} MB.");
        }

        var usage = await UsageAsync(db, orgs, ct);
        if (usage.UsedBytes + req.Size > usage.QuotaBytes)
        {
            return Results.Problem(statusCode: 413, title: "Not enough storage left for this file.",
                detail: $"Your organization has used {Mb(usage.UsedBytes)} of {Mb(usage.QuotaBytes)}.",
                extensions: new Dictionary<string, object?> { ["usedBytes"] = usage.UsedBytes, ["quotaBytes"] = usage.QuotaBytes });
        }

        Guid? folderId;
        if (req.TicketId is { } ticketId)
        {
            if (await tickets.GetAsync(ticketId, ct) is not { } ticket || ticket.ProjectId != projectId)
            {
                return PermissionFilters.NotFound();
            }

            if (!http.ProjectAccess().Can(Permissions.TicketEdit))
            {
                return PermissionFilters.Forbidden();
            }

            folderId = await AssetsFolderIdAsync(db, projectId, ct);
        }
        else
        {
            if (req.FolderId is { } id && !await db.Folders.AnyAsync(f => f.Id == id && f.ProjectId == projectId && f.Kind != FolderKind.Assets, ct))
            {
                return Invalid("folderId", "Pick a folder in this Drive (files reach Assets by attaching them to a ticket).");
            }

            folderId = req.FolderId;
        }

        var file = new DriveFile
        {
            OrgId = me.OrgId,
            ProjectId = projectId,
            FolderId = folderId,
            Name = name,
            ContentType = FileTypes.ContentTypeOf(name),
            Size = req.Size,
            UploadedBy = me.UserId,
            UploadedByName = me.Name,
        };
        db.Files.Add(file);
        if (req.TicketId is { } linkTo)
        {
            db.Links.Add(new FileLink { FileId = file.Id, ProjectId = projectId, TicketId = linkTo, CommentId = req.CommentId });
        }

        await db.SaveChangesAsync(ct);
        return Results.Ok(new { FileId = file.Id, UploadUrl = store.UploadUrl(file.BlobPath, LinkLife), ExpiresAt = DateTimeOffset.UtcNow.Add(LinkLife) });
    }

    /// <summary>POST drive/files/{fileId}/confirm: the uploader says the PUT finished; the blob's size must match, else it is thrown away.</summary>
    /// <param name="projectId">The project.</param>
    /// <param name="fileId">The file.</param>
    /// <param name="http">The request (checked access).</param>
    /// <param name="db">The module database.</param>
    /// <param name="store">The blob store.</param>
    /// <param name="tickets">Tickets module API.</param>
    /// <param name="me">The signed-in user.</param>
    /// <param name="logs">Logs a thumbnail that failed.</param>
    /// <param name="ct">Cancels the request.</param>
    private static async Task<IResult> Confirm(
        Guid projectId, Guid fileId, HttpContext http, FilesDbContext db, IFileStore store, ITicketsApi tickets, ICurrentUser me, ILoggerFactory logs, CancellationToken ct)
    {
        var f = await db.Files.FirstOrDefaultAsync(x => x.Id == fileId && x.ProjectId == projectId && x.UploadedBy == me.UserId, ct);
        if (f is null)
        {
            return PermissionFilters.NotFound();
        }

        if (f.ConfirmedAt is null)
        {
            var size = await store.SizeAsync(f.BlobPath, ct);
            if (size is null)
            {
                return Results.Problem(statusCode: 409, title: "The upload hasn't finished.");
            }

            if (size != f.Size)
            {
                await RemoveForGoodAsync(db, store, f, ct);
                return Invalid("size", "The uploaded file doesn't match what was announced. Try again.");
            }

            f.ConfirmedAt = DateTimeOffset.UtcNow;
            if (FileTypes.IsImage(f.Name))
            {
                try
                {
                    f.HasThumb = await Thumbnails.MakeAsync(store, f.BlobPath, ct);
                }
                catch (Exception e) when (e is not OperationCanceledException)
                {
                    // A missing thumbnail only means the full image loads; the upload itself is fine.
                    logs.CreateLogger("Files.Thumbnails").LogWarning(e, "No thumbnail for file {FileId}", f.Id);
                }
            }

            await db.SaveChangesAsync(ct);
        }

        return Results.Ok(View(f, await UsedInAsync(db, tickets, http.ProjectAccess().Key, [f.Id], ct)));
    }

    /// <summary>GET drive/files/{fileId}/content: 302 to a 5-minute read link. Images and PDFs open inline unless ?download=true.</summary>
    /// <param name="projectId">The project.</param>
    /// <param name="fileId">The file.</param>
    /// <param name="download">True to force a download.</param>
    /// <param name="thumb">True for the small preview (falls back to the original when there is none).</param>
    /// <param name="db">The module database.</param>
    /// <param name="store">The blob store.</param>
    /// <param name="ct">Cancels the request.</param>
    private static async Task<IResult> Content(Guid projectId, Guid fileId, bool? download, bool? thumb, FilesDbContext db, IFileStore store, CancellationToken ct)
    {
        var f = await db.Files.FirstOrDefaultAsync(x => x.Id == fileId && x.ProjectId == projectId && x.ConfirmedAt != null, ct);
        if (f is null || !store.IsReady)
        {
            return PermissionFilters.NotFound();
        }

        if (thumb == true && download != true && f.HasThumb)
        {
            return Results.Redirect(store.ReadUrl(Thumbnails.PathOf(f.BlobPath), Path.ChangeExtension(f.Name, ".webp"), "image/webp", true, LinkLife).ToString());
        }

        var inline = download != true && FileTypes.IsInline(f.Name);
        return Results.Redirect(store.ReadUrl(f.BlobPath, f.Name, FileTypes.ContentTypeOf(f.Name), inline, LinkLife).ToString());
    }

    /// <summary>PATCH drive/files/{fileId}: rename and/or move. Files never move into or out of Assets (they follow their tickets).</summary>
    /// <param name="projectId">The project.</param>
    /// <param name="fileId">The file.</param>
    /// <param name="req">New name and/or folder.</param>
    /// <param name="http">The request (checked access).</param>
    /// <param name="db">The module database.</param>
    /// <param name="tickets">Tickets module API.</param>
    /// <param name="me">The signed-in user.</param>
    /// <param name="ct">Cancels the request.</param>
    private static async Task<IResult> MoveFile(
        Guid projectId, Guid fileId, MoveRequest req, HttpContext http, FilesDbContext db, ITicketsApi tickets, ICurrentUser me, CancellationToken ct)
    {
        var access = http.ProjectAccess();
        var f = await db.Files.FirstOrDefaultAsync(x => x.Id == fileId && x.ProjectId == projectId && x.ConfirmedAt != null && x.DeletedAt == null, ct);
        if (f is null)
        {
            return PermissionFilters.NotFound();
        }

        if (!CanChange(access, f.UploadedBy, me))
        {
            return PermissionFilters.Forbidden();
        }

        if (req.Name is not null)
        {
            var name = FileTypes.CleanName(req.Name);
            if (name.Length == 0 || FileTypes.IsBlocked(name) || !string.Equals(Path.GetExtension(name), Path.GetExtension(f.Name), StringComparison.OrdinalIgnoreCase))
            {
                return Invalid("name", "Keep the file's extension and use a name that isn't empty.");
            }

            f.Name = name;
        }

        if (req.FolderId is not null || req.ToRoot)
        {
            var assets = await db.Folders.Where(x => x.ProjectId == projectId && x.Kind == FolderKind.Assets).Select(x => (Guid?)x.Id).FirstOrDefaultAsync(ct);
            if (f.FolderId == assets && assets is not null)
            {
                return Invalid("folderId", "Files in Assets follow their tickets and can't be moved.");
            }

            if (req.FolderId is { } to && !await db.Folders.AnyAsync(x => x.Id == to && x.ProjectId == projectId && x.Kind != FolderKind.Assets, ct))
            {
                return Invalid("folderId", "Pick a folder in this Drive (not Assets).");
            }

            f.FolderId = req.ToRoot ? null : req.FolderId;
        }

        await db.SaveChangesAsync(ct);
        return Results.Ok(View(f, await UsedInAsync(db, tickets, access.Key, [f.Id], ct)));
    }

    /// <summary>
    /// DELETE drive/files/{fileId}: an unfinished upload is removed for good (cancel); a file goes to the trash.
    /// A file still used in tickets answers 409 with those tickets unless ?confirm=true, which unlinks it from them first (FR-17.6).
    /// </summary>
    /// <param name="projectId">The project.</param>
    /// <param name="fileId">The file.</param>
    /// <param name="confirm">True once the user saw the "used in" warning.</param>
    /// <param name="http">The request (checked access).</param>
    /// <param name="db">The module database.</param>
    /// <param name="store">The blob store.</param>
    /// <param name="tickets">Tickets module API.</param>
    /// <param name="me">The signed-in user.</param>
    /// <param name="audit">Audit log.</param>
    /// <param name="ct">Cancels the request.</param>
    private static async Task<IResult> DeleteFile(
        Guid projectId, Guid fileId, bool? confirm, HttpContext http, FilesDbContext db, IFileStore store, ITicketsApi tickets, ICurrentUser me, IAuditLog audit, CancellationToken ct)
    {
        var access = http.ProjectAccess();
        var f = await db.Files.FirstOrDefaultAsync(x => x.Id == fileId && x.ProjectId == projectId && x.DeletedAt == null, ct);
        if (f is null)
        {
            return PermissionFilters.NotFound();
        }

        if (f.ConfirmedAt is null)
        {
            if (f.UploadedBy != me.UserId)
            {
                return PermissionFilters.NotFound();
            }

            await RemoveForGoodAsync(db, store, f, ct);
            return Results.NoContent();
        }

        if (!CanChange(access, f.UploadedBy, me))
        {
            return PermissionFilters.Forbidden();
        }

        var links = await db.Links.Where(l => l.FileId == f.Id).ToListAsync(ct);
        if (links.Count > 0 && confirm != true)
        {
            var usedIn = (await UsedInAsync(db, tickets, access.Key, [f.Id], ct)).GetValueOrDefault(f.Id, []);
            return Results.Problem(statusCode: 409, title: $"This file is used in {usedIn.Count} ticket{(usedIn.Count == 1 ? "" : "s")}.",
                detail: "Deleting it removes it from those tickets too.", extensions: new Dictionary<string, object?> { ["usedIn"] = usedIn });
        }

        db.Links.RemoveRange(links);
        f.DeletedAt = DateTimeOffset.UtcNow;
        await db.SaveChangesAsync(ct);
        await audit.WriteAsync(AuditActions.FileDeleted, f.Name, access.Name, ct: ct);
        return Results.NoContent();
    }

    /// <summary>POST drive/files/{fileId}/restore: back from the trash. A former attachment comes back to the top level (it has no tickets now).</summary>
    /// <param name="projectId">The project.</param>
    /// <param name="fileId">The file.</param>
    /// <param name="http">The request (checked access).</param>
    /// <param name="db">The module database.</param>
    /// <param name="tickets">Tickets module API.</param>
    /// <param name="me">The signed-in user.</param>
    /// <param name="ct">Cancels the request.</param>
    private static async Task<IResult> Restore(Guid projectId, Guid fileId, HttpContext http, FilesDbContext db, ITicketsApi tickets, ICurrentUser me, CancellationToken ct)
    {
        var access = http.ProjectAccess();
        var f = await db.Files.FirstOrDefaultAsync(x => x.Id == fileId && x.ProjectId == projectId && x.DeletedAt != null, ct);
        if (f is null)
        {
            return PermissionFilters.NotFound();
        }

        if (!CanChange(access, f.UploadedBy, me))
        {
            return PermissionFilters.Forbidden();
        }

        if (f.FolderId is { } folderId && !await db.Folders.AnyAsync(x => x.Id == folderId && x.Kind != FolderKind.Assets, ct))
        {
            f.FolderId = null;
        }

        f.DeletedAt = null;
        await db.SaveChangesAsync(ct);
        return Results.Ok(View(f, await UsedInAsync(db, tickets, access.Key, [f.Id], ct)));
    }

    /// <summary>POST drive/folders: a folder, or a dated folder named from today in the project's time zone.</summary>
    /// <param name="projectId">The project.</param>
    /// <param name="req">Name, parent and whether it is dated.</param>
    /// <param name="db">The module database.</param>
    /// <param name="projects">Projects module API (time zone).</param>
    /// <param name="me">The signed-in user.</param>
    /// <param name="ct">Cancels the request.</param>
    private static async Task<IResult> CreateFolder(Guid projectId, FolderRequest req, FilesDbContext db, IProjectsApi projects, ICurrentUser me, CancellationToken ct)
    {
        var title = CleanFolderName(req.Name);
        var name = req.Dated ? $"{(await projects.GetSprintRulesAsync(projectId, ct)).Today:yyyy-MM-dd} {title}".Trim() : title;
        if (name.Length == 0)
        {
            return Invalid("name", "Name the folder.");
        }

        if (req.ParentId is { } parent && !await db.Folders.AnyAsync(x => x.Id == parent && x.ProjectId == projectId && x.Kind != FolderKind.Assets, ct))
        {
            return Invalid("parentId", "Pick a folder in this Drive (not Assets).");
        }

        var folder = new DriveFolder { ProjectId = projectId, ParentId = req.ParentId, Name = name, Kind = req.Dated ? FolderKind.Dated : FolderKind.Normal, CreatedBy = me.UserId };
        db.Folders.Add(folder);
        await db.SaveChangesAsync(ct);
        return Results.Ok(new { folder.Id, folder.Name, folder.ParentId, folder.Kind, folder.CreatedBy, folder.CreatedAt });
    }

    /// <summary>PATCH drive/folders/{folderId}: rename and/or move (never Assets, never into itself).</summary>
    /// <param name="projectId">The project.</param>
    /// <param name="folderId">The folder.</param>
    /// <param name="req">New name and/or parent.</param>
    /// <param name="http">The request (checked access).</param>
    /// <param name="db">The module database.</param>
    /// <param name="me">The signed-in user.</param>
    /// <param name="ct">Cancels the request.</param>
    private static async Task<IResult> MoveFolder(Guid projectId, Guid folderId, MoveRequest req, HttpContext http, FilesDbContext db, ICurrentUser me, CancellationToken ct)
    {
        var all = await db.Folders.Where(x => x.ProjectId == projectId).ToListAsync(ct);
        var folder = all.FirstOrDefault(x => x.Id == folderId);
        if (folder is null)
        {
            return PermissionFilters.NotFound();
        }

        if (folder.Kind == FolderKind.Assets)
        {
            return Invalid("folderId", "Assets is made by the system and can't be renamed or moved.");
        }

        if (!CanChange(http.ProjectAccess(), folder.CreatedBy, me))
        {
            return PermissionFilters.Forbidden();
        }

        if (req.Name is not null)
        {
            var name = CleanFolderName(req.Name);
            if (name.Length == 0)
            {
                return Invalid("name", "Name the folder.");
            }

            folder.Name = name;
        }

        if (req.FolderId is { } to)
        {
            // Walk up from the new parent: reaching this folder would make a loop.
            for (var at = all.FirstOrDefault(x => x.Id == to); ; at = all.FirstOrDefault(x => x.Id == at.ParentId))
            {
                if (at is null || at.Kind == FolderKind.Assets || at.Id == folder.Id)
                {
                    return Invalid("folderId", "Pick another folder (not Assets, not this folder or one inside it).");
                }

                if (at.ParentId is null)
                {
                    break;
                }
            }

            folder.ParentId = to;
        }
        else if (req.ToRoot)
        {
            folder.ParentId = null;
        }

        await db.SaveChangesAsync(ct);
        return Results.Ok(new { folder.Id, folder.Name, folder.ParentId, folder.Kind, folder.CreatedBy, folder.CreatedAt });
    }

    /// <summary>DELETE drive/folders/{folderId}: only empty folders (no sub-folders, no live files); trashed files in it move to the top level.</summary>
    /// <param name="projectId">The project.</param>
    /// <param name="folderId">The folder.</param>
    /// <param name="http">The request (checked access).</param>
    /// <param name="db">The module database.</param>
    /// <param name="me">The signed-in user.</param>
    /// <param name="ct">Cancels the request.</param>
    private static async Task<IResult> DeleteFolder(Guid projectId, Guid folderId, HttpContext http, FilesDbContext db, ICurrentUser me, CancellationToken ct)
    {
        var folder = await db.Folders.FirstOrDefaultAsync(x => x.Id == folderId && x.ProjectId == projectId, ct);
        if (folder is null)
        {
            return PermissionFilters.NotFound();
        }

        if (folder.Kind == FolderKind.Assets)
        {
            return Invalid("folderId", "Assets is made by the system and can't be deleted.");
        }

        if (!CanChange(http.ProjectAccess(), folder.CreatedBy, me))
        {
            return PermissionFilters.Forbidden();
        }

        if (await db.Folders.AnyAsync(x => x.ParentId == folderId, ct) || await db.Files.AnyAsync(x => x.FolderId == folderId && x.DeletedAt == null, ct))
        {
            return Results.Problem(statusCode: 409, title: "Empty the folder first (move or delete its files and folders).");
        }

        await db.Files.Where(x => x.FolderId == folderId).ForEachAsync(x => x.FolderId = null, ct);
        db.Folders.Remove(folder);
        await db.SaveChangesAsync(ct);
        return Results.NoContent();
    }

    /// <summary>GET tickets/{ticketId}/attachments: the ticket's files (comment ones carry their commentId), oldest first.</summary>
    /// <param name="projectId">The project.</param>
    /// <param name="ticketId">The ticket.</param>
    /// <param name="http">The request (checked access).</param>
    /// <param name="db">The module database.</param>
    /// <param name="tickets">Tickets module API.</param>
    /// <param name="ct">Cancels the request.</param>
    private static async Task<IResult> Attachments(Guid projectId, Guid ticketId, HttpContext http, FilesDbContext db, ITicketsApi tickets, CancellationToken ct)
    {
        if (await tickets.GetAsync(ticketId, ct) is not { } ticket || ticket.ProjectId != projectId)
        {
            return PermissionFilters.NotFound();
        }

        var rows = await (from l in db.Links
                          join f in db.Files on l.FileId equals f.Id
                          where l.TicketId == ticketId && f.ConfirmedAt != null && f.DeletedAt == null
                          orderby f.CreatedAt
                          select new { f, l.CommentId }).ToListAsync(ct);
        var usedIn = await UsedInAsync(db, tickets, http.ProjectAccess().Key, rows.Select(r => r.f.Id).ToList(), ct);
        return Results.Ok(rows.Select(r => new { File = View(r.f, usedIn), r.CommentId }));
    }

    /// <summary>DELETE tickets/{ticketId}/attachments/{fileId}: removes the link only; a file with no links left goes to the trash.</summary>
    /// <param name="projectId">The project.</param>
    /// <param name="ticketId">The ticket.</param>
    /// <param name="fileId">The file.</param>
    /// <param name="db">The module database.</param>
    /// <param name="tickets">Tickets module API.</param>
    /// <param name="ct">Cancels the request.</param>
    private static async Task<IResult> Unlink(Guid projectId, Guid ticketId, Guid fileId, FilesDbContext db, ITicketsApi tickets, CancellationToken ct)
    {
        if (await tickets.GetAsync(ticketId, ct) is not { } ticket || ticket.ProjectId != projectId)
        {
            return PermissionFilters.NotFound();
        }

        var links = await db.Links.Where(l => l.FileId == fileId && l.ProjectId == projectId).ToListAsync(ct);
        var mine = links.Where(l => l.TicketId == ticketId).ToList();
        if (mine.Count == 0)
        {
            return PermissionFilters.NotFound();
        }

        db.Links.RemoveRange(mine);
        // Only an upload made as an attachment (Assets folder) goes to the trash with its last link; a file attached from the Drive stays in its folder.
        if (mine.Count == links.Count && await db.Files.FirstOrDefaultAsync(f => f.Id == fileId, ct) is { } file
            && await db.Folders.AnyAsync(d => d.Id == file.FolderId && d.Kind == FolderKind.Assets, ct))
        {
            file.DeletedAt = DateTimeOffset.UtcNow;
        }

        await db.SaveChangesAsync(ct);
        return Results.NoContent();
    }

    /// <summary>
    /// POST tickets/{ticketId}/attachments/from-drive {fileId} (FR-17.5): links a Drive file of the same project to the ticket. No copy: one blob,
    /// and the ticket shows in the file's "Used in". Linking twice is a no-op.
    /// </summary>
    /// <param name="projectId">The project.</param>
    /// <param name="ticketId">The ticket.</param>
    /// <param name="req">The file.</param>
    /// <param name="http">The request (checked access).</param>
    /// <param name="db">The module database.</param>
    /// <param name="tickets">Tickets module API.</param>
    /// <param name="ct">Cancels the request.</param>
    private static async Task<IResult> LinkFromDrive(Guid projectId, Guid ticketId, LinkFileRequest req, HttpContext http, FilesDbContext db, ITicketsApi tickets, CancellationToken ct)
    {
        if (await tickets.GetAsync(ticketId, ct) is not { } ticket || ticket.ProjectId != projectId)
        {
            return PermissionFilters.NotFound();
        }

        var f = await db.Files.FirstOrDefaultAsync(x => x.Id == req.FileId && x.ProjectId == projectId && x.ConfirmedAt != null && x.DeletedAt == null, ct);
        if (f is null)
        {
            return PermissionFilters.NotFound();
        }

        if (!await db.Links.AnyAsync(l => l.FileId == f.Id && l.TicketId == ticketId && l.CommentId == null, ct))
        {
            db.Links.Add(new FileLink { FileId = f.Id, ProjectId = projectId, TicketId = ticketId });
            await db.SaveChangesAsync(ct);
        }

        return Results.Ok(View(f, await UsedInAsync(db, tickets, http.ProjectAccess().Key, [f.Id], ct)));
    }

    /// <summary>GET /api/org/storage: the org's used bytes and plan quota (Admin bar, Drive footer).</summary>
    /// <param name="db">The module database.</param>
    /// <param name="orgs">Orgs module API.</param>
    /// <param name="me">The signed-in user.</param>
    /// <param name="ct">Cancels the request.</param>
    private static async Task<IResult> Usage(FilesDbContext db, IOrgsApi orgs, ICurrentUser me, CancellationToken ct) =>
        !me.IsAuthenticated ? Results.Problem(statusCode: 401, title: "Sign in first.")
        : await me.GetOrgRoleAsync(ct) is null ? PermissionFilters.Forbidden()
        : Results.Ok(await UsageAsync(db, orgs, ct));

    /// <summary>Storage use of the current org.</summary>
    /// <param name="UsedBytes">Every stored file, including uploads in progress and the trash.</param>
    /// <param name="QuotaBytes">The plan's quota.</param>
    public sealed record StorageUsage(long UsedBytes, long QuotaBytes);

    /// <summary>Sums the org's files (query filter = this org) and reads its plan quota.</summary>
    /// <param name="db">The module database.</param>
    /// <param name="orgs">Orgs module API.</param>
    /// <param name="ct">Cancels the request.</param>
    private static async Task<StorageUsage> UsageAsync(FilesDbContext db, IOrgsApi orgs, CancellationToken ct) =>
        new(await db.Files.SumAsync(f => (long?)f.Size, ct) ?? 0, Plans.StorageQuotaBytes(await orgs.GetPlanAsync(ct)));

    /// <summary>The project's Assets folder id, made on first use (a unique index settles a race; the loser reads the winner's).</summary>
    /// <param name="db">The module database.</param>
    /// <param name="projectId">The project.</param>
    /// <param name="ct">Cancels the request.</param>
    private static async Task<Guid> AssetsFolderIdAsync(FilesDbContext db, Guid projectId, CancellationToken ct)
    {
        if (await db.Folders.Where(f => f.ProjectId == projectId && f.Kind == FolderKind.Assets).Select(f => (Guid?)f.Id).FirstOrDefaultAsync(ct) is { } id)
        {
            return id;
        }

        var assets = new DriveFolder { ProjectId = projectId, Name = "Assets", Kind = FolderKind.Assets };
        db.Folders.Add(assets);
        try
        {
            await db.SaveChangesAsync(ct);
            return assets.Id;
        }
        catch (DbUpdateException)
        {
            db.Entry(assets).State = EntityState.Detached;
            return await db.Folders.Where(f => f.ProjectId == projectId && f.Kind == FolderKind.Assets).Select(f => f.Id).FirstAsync(ct);
        }
    }

    /// <summary>"Used in" tickets per file id, with keys like MA-142.</summary>
    /// <param name="db">The module database.</param>
    /// <param name="tickets">Tickets module API.</param>
    /// <param name="projectKey">The project's key.</param>
    /// <param name="fileIds">The files.</param>
    /// <param name="ct">Cancels the request.</param>
    private static async Task<Dictionary<Guid, List<UsedIn>>> UsedInAsync(FilesDbContext db, ITicketsApi tickets, string projectKey, List<Guid> fileIds, CancellationToken ct)
    {
        var links = await db.Links.Where(l => fileIds.Contains(l.FileId)).ToListAsync(ct);
        var refs = (await tickets.GetManyAsync(links.Select(l => l.TicketId).Distinct().ToList(), ct)).ToDictionary(t => t.Id);
        return links.Where(l => refs.ContainsKey(l.TicketId))
            .GroupBy(l => l.FileId)
            .ToDictionary(g => g.Key, g => g.Select(l => new UsedIn(l.TicketId, $"{projectKey}-{refs[l.TicketId].Number}", refs[l.TicketId].Title, l.CommentId)).ToList());
    }

    /// <summary>Deletes the blob, links and row of a file (cancelled or mismatched upload).</summary>
    /// <param name="db">The module database.</param>
    /// <param name="store">The blob store.</param>
    /// <param name="f">The file.</param>
    /// <param name="ct">Cancels the request.</param>
    private static async Task RemoveForGoodAsync(FilesDbContext db, IFileStore store, DriveFile f, CancellationToken ct)
    {
        await store.DeleteAsync(f.BlobPath, ct);
        db.Links.RemoveRange(await db.Links.Where(l => l.FileId == f.Id).ToListAsync(ct));
        db.Files.Remove(f);
        await db.SaveChangesAsync(ct);
    }

    /// <summary>Owner of the item, or someone with file.delete.any (FR-17.8).</summary>
    /// <param name="access">The caller's project access.</param>
    /// <param name="ownerId">Who uploaded or made it.</param>
    /// <param name="me">The signed-in user.</param>
    private static bool CanChange(ProjectAccess access, Guid ownerId, ICurrentUser me) =>
        access.Can(Permissions.FileDeleteAny) || (ownerId == me.UserId && access.Can(Permissions.FileUpload));

    /// <summary>A folder name: no slashes or control characters, at most 120 characters.</summary>
    /// <param name="name">Name from the client.</param>
    private static string CleanFolderName(string? name)
    {
        var clean = new string((name ?? "").Where(c => !char.IsControl(c) && c is not ('/' or '\\')).ToArray()).Trim();
        return clean.Length > 120 ? clean[..120].Trim() : clean;
    }

    /// <summary>A file as the client sees it.</summary>
    /// <param name="f">The file.</param>
    /// <param name="usedIn">"Used in" tickets per file.</param>
    private static object View(DriveFile f, Dictionary<Guid, List<UsedIn>> usedIn) => new
    {
        f.Id,
        f.Name,
        f.ContentType,
        f.Size,
        f.FolderId,
        f.UploadedBy,
        f.UploadedByName,
        f.CreatedAt,
        f.DeletedAt,
        Image = FileTypes.IsImage(f.Name),
        Preview = FileTypes.IsInline(f.Name),
        UsedIn = usedIn.GetValueOrDefault(f.Id, []),
    };

    /// <summary>400 validation problem on one field.</summary>
    /// <param name="field">The field name.</param>
    /// <param name="message">What to fix.</param>
    private static IResult Invalid(string field, string message) => Results.ValidationProblem(new Dictionary<string, string[]> { [field] = [message] });

    /// <summary>Bytes as "12.3 MB".</summary>
    /// <param name="bytes">Byte count.</param>
    private static string Mb(long bytes) => $"{bytes / 1024d / 1024d:0.#} MB";
}
