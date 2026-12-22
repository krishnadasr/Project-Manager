using Files.Domain;
using Files.Infrastructure;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.EntityFrameworkCore;
using Platform;

namespace Files.Endpoints;

/// <summary>Starts an export.</summary>
/// <param name="Format">CSV or JSON.</param>
public sealed record ExportRequest(ExportFormat Format);

/// <summary>Project exports (FR-12.3): Project Manager and Org Admin.</summary>
public static class ExportEndpoints
{
    /// <summary>Maps /api/projects/{projectId}/exports.</summary>
    /// <param name="app">The route builder.</param>
    public static void MapExportEndpoints(this IEndpointRouteBuilder app)
    {
        var g = app.MapGroup("/api/projects/{projectId:guid}/exports");
        g.MapGet("/", List).RequireProjectPermission(Permissions.ProjectSettingsEdit);
        g.MapPost("/", Start).RequireProjectPermission(Permissions.ProjectSettingsEdit);
        g.MapGet("/{exportId:guid}/download", Download).RequireProjectPermission(Permissions.ProjectSettingsEdit);
    }

    /// <summary>GET: exports of the last 24 hours.</summary>
    private static async Task<IResult> List(Guid projectId, FilesDbContext db, TimeProvider time, CancellationToken ct)
    {
        var (from, givenUp) = (time.GetUtcNow() - ProjectExport.KeptFor, time.GetUtcNow() - ProjectExport.GivenUpAfter);
        return Results.Ok(await db.Exports.Where(e => e.ProjectId == projectId && e.CreatedAt > from).OrderByDescending(e => e.CreatedAt)
            .Select(e => new { e.Id, e.Format, e.FileName, e.CreatedAt, Ready = e.ReadyAt != null, Failed = e.ReadyAt == null && e.CreatedAt < givenUp }).ToListAsync(ct));
    }

    /// <summary>POST: queues an export; one at a time per project and format.</summary>
    private static async Task<IResult> Start(
        Guid projectId, ExportRequest req, HttpContext http, FilesDbContext db, IFileStore store, ICurrentUser me, IAuditLog audit, TimeProvider time, CancellationToken ct)
    {
        if (!Enum.IsDefined(req.Format))
        {
            return Results.ValidationProblem(new Dictionary<string, string[]> { ["format"] = ["Pick CSV or JSON."] });
        }

        if (!store.IsReady)
        {
            return Results.Problem(statusCode: 503, title: "File storage is not set up yet.");
        }

        var now = time.GetUtcNow();
        var since = now - ProjectExport.GivenUpAfter;
        if (await db.Exports.AnyAsync(e => e.ProjectId == projectId && e.Format == req.Format && e.ReadyAt == null && e.CreatedAt > since, ct))
        {
            return Results.Problem(statusCode: 409, title: "This export is already being prepared.");
        }

        var access = http.ProjectAccess();
        var export = new ProjectExport
        {
            ProjectId = projectId, UserId = me.UserId, Format = req.Format, CreatedAt = now,
            FileName = $"{access.Key}-{now:yyyy-MM-dd}.{(req.Format == ExportFormat.Csv ? "csv" : "json")}",
        };
        db.Exports.Add(export);
        db.Outbox.Add(new ExportRequested(export.Id));
        await db.SaveChangesAsync(ct);
        await audit.WriteAsync(AuditActions.Exported, access.Name, $"Whole project as {req.Format.ToString().ToUpperInvariant()}", ct: ct);
        return Results.Accepted(null, new { export.Id });
    }

    /// <summary>GET download: sends the browser to a five-minute link to the file. The permission is checked on every download.</summary>
    private static async Task<IResult> Download(Guid projectId, Guid exportId, FilesDbContext db, IFileStore store, TimeProvider time, CancellationToken ct)
    {
        var from = time.GetUtcNow() - ProjectExport.KeptFor;
        var e = await db.Exports.FirstOrDefaultAsync(x => x.Id == exportId && x.ProjectId == projectId && x.ReadyAt != null && x.CreatedAt > from, ct);
        return e is null || !store.IsReady
            ? PermissionFilters.NotFound()
            : Results.Redirect(store.ReadUrl(e.BlobPath, e.FileName, e.Format == ExportFormat.Csv ? "text/csv" : "application/json", inline: false, TimeSpan.FromMinutes(5)).ToString());
    }
}
