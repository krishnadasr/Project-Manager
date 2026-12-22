using System.Text.Json;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.EntityFrameworkCore;
using Orgs.Application;
using Platform;
using Projects.Application;
using Tickets.Application;
using Tickets.Domain;
using Tickets.Infrastructure;

namespace Tickets.Endpoints;

/// <summary>A CSV file to check or import.</summary>
/// <param name="Csv">The file's text.</param>
/// <param name="FileName">Its name.</param>
/// <param name="Mapping">Field per column; null = suggest one.</param>
public sealed record ImportRequest(string? Csv, string? FileName, string?[]? Mapping);

/// <summary>CSV import (FR-12.3): dry run, import, undo. Creates tickets only; it never changes an existing one.</summary>
public static class ImportEndpoints
{
    /// <summary>Rows with problems listed in a preview.</summary>
    private const int NotesShown = 200;

    /// <summary>Maps /api/projects/{projectId}/imports (Project Manager and Org Admin).</summary>
    /// <param name="app">The route builder.</param>
    public static void MapImportEndpoints(this IEndpointRouteBuilder app)
    {
        var g = app.MapGroup("/api/projects/{projectId:guid}/imports");
        g.MapGet("/", List).RequireProjectPermission(Permissions.ProjectSettingsEdit);
        g.MapPost("/preview", Preview).RequireProjectPermission(Permissions.ProjectSettingsEdit);
        g.MapPost("/", Import).RequireProjectPermission(Permissions.ProjectSettingsEdit);
        g.MapPost("/{importId:guid}/undo", Undo).RequireProjectPermission(Permissions.ProjectSettingsEdit);
    }

    /// <summary>GET: the last imports.</summary>
    private static async Task<IResult> List(Guid projectId, TicketsDbContext db, TimeProvider time, CancellationToken ct)
    {
        var limit = time.GetUtcNow() - ImportJob.UndoFor;
        return Results.Ok(await db.Imports.Where(i => i.ProjectId == projectId).OrderByDescending(i => i.At).Take(10)
            .Select(i => new { i.Id, i.At, i.FileName, i.Count, i.UndoneAt, CanUndo = i.UndoneAt == null && i.At > limit }).ToListAsync(ct));
    }

    /// <summary>POST preview: the dry run. Nothing is saved.</summary>
    private static async Task<IResult> Preview(Guid projectId, ImportRequest req, TicketsDbContext db, IProjectsApi projects, IOrgsApi orgs, CancellationToken ct)
    {
        var (import, r, error) = await ReadAsync(projectId, req, db, projects, orgs, ct);
        return error ?? Results.Ok(new
        {
            r!.Headers, r.Mapping, import!.Fields, r.Total, Ready = r.Ready.Count, ErrorCount = r.Errors.Count,
            Errors = r.Errors.Take(NotesShown), Warnings = r.Warnings.Take(NotesShown), WarningCount = r.Warnings.Count,
            Sample = r.Ready.Take(5).Select(x => new { x.Row, x.Ticket.Title, x.Ticket.Type, x.Ticket.Priority, x.Ticket.DueDate }),
        });
    }

    /// <summary>POST: creates a ticket for every row without a problem, all or none.</summary>
    private static async Task<IResult> Import(
        Guid projectId, ImportRequest req, HttpContext http, TicketsDbContext db, IProjectsApi projects, IOrgsApi orgs, ICurrentUser me, IAuditLog audit, TimeProvider time, CancellationToken ct)
    {
        var (_, r, error) = await ReadAsync(projectId, req, db, projects, orgs, ct);
        if (error is not null)
        {
            return error;
        }

        if (r!.Ready.Count == 0)
        {
            return TicketEndpoints.Invalid("csv", "No row can be imported. Fix the problems and try again.");
        }

        var now = time.GetUtcNow();
        var file = Path.GetFileName(req.FileName ?? "") is { Length: > 0 } n ? n[..Math.Min(n.Length, 200)] : "tickets.csv";
        var mapping = r.Headers.Select((h, i) => (Header: h.Trim(), Field: r.Mapping[i])).GroupBy(x => x.Header).ToDictionary(g => g.Key, g => g.First().Field);
        var job = new ImportJob { ProjectId = projectId, UserId = me.UserId, At = now, FileName = file, Count = r.Ready.Count, Mapping = JsonSerializer.Serialize(mapping) };
        await using var tx = await db.Database.BeginTransactionAsync(ct);
        var number = await db.NextNumberAsync(projectId, ct, r.Ready.Count) - r.Ready.Count;
        db.Imports.Add(job);
        foreach (var (_, t) in r.Ready)
        {
            number++;
            (t.ProjectId, t.Number, t.Rank, t.ImportId, t.ReporterUserId, t.CreatedAt, t.UpdatedAt) = (projectId, number, number, job.Id, me.UserId, now, now);
            db.Tickets.Add(t);
            // Written directly, not as an event per ticket: an import tells nobody about 5,000 new tickets.
            db.Activity.Add(new TicketActivity { Id = Guid.CreateVersion7(), TicketId = t.Id, ActorName = me.Name, ActorUserId = me.UserId, Kind = "Created", Changes = [new FieldChange("Import", null, file)], At = now });
        }

        await db.SaveChangesAsync(ct);
        await tx.CommitAsync(ct);
        await audit.WriteAsync(AuditActions.Imported, http.ProjectAccess().Name, $"{job.Count} tickets from {file}", ct: ct);
        return Results.Ok(new { job.Id, job.Count, Skipped = r.Errors.Count });
    }

    /// <summary>POST undo: within 24 hours, deletes the tickets this import created, and only those.</summary>
    private static async Task<IResult> Undo(Guid projectId, Guid importId, HttpContext http, TicketsDbContext db, IAuditLog audit, TimeProvider time, CancellationToken ct)
    {
        var job = await db.Imports.FirstOrDefaultAsync(i => i.Id == importId && i.ProjectId == projectId, ct);
        if (job is null)
        {
            return PermissionFilters.NotFound();
        }

        if (job.UndoneAt is not null || job.At <= time.GetUtcNow() - ImportJob.UndoFor)
        {
            return Results.Problem(statusCode: 409, title: job.UndoneAt is not null ? "This import was already undone." : "An import can be undone for 24 hours.");
        }

        await using var tx = await db.Database.BeginTransactionAsync(ct);
        var ids = await db.Tickets.Where(t => t.ImportId == importId).Select(t => t.Id).ToListAsync(ct);
        await db.Tickets.Where(t => t.ParentId != null && ids.Contains(t.ParentId.Value) && t.ImportId != importId).ExecuteUpdateAsync(s => s.SetProperty(t => t.ParentId, (Guid?)null), ct);
        await db.Tickets.Where(t => t.BlockedByTicketId != null && ids.Contains(t.BlockedByTicketId.Value)).ExecuteUpdateAsync(s => s.SetProperty(t => t.BlockedByTicketId, (Guid?)null), ct);
        await db.DeleteTicketsAsync(db.Tickets.Where(t => t.ImportId == importId).Select(t => t.Id), ct);
        job.UndoneAt = time.GetUtcNow();
        db.Outbox.Add(new TicketsDeleted(projectId, ids));
        await db.SaveChangesAsync(ct);
        await tx.CommitAsync(ct);
        await audit.WriteAsync(AuditActions.ImportUndone, http.ProjectAccess().Name, $"{ids.Count} tickets from {job.FileName}", ct: ct);
        return Results.Ok(new { Deleted = ids.Count });
    }

    /// <summary>Parses the file and checks every row against the project.</summary>
    private static async Task<(TicketImport? Import, ImportResult? Result, IResult? Error)> ReadAsync(
        Guid projectId, ImportRequest req, TicketsDbContext db, IProjectsApi projects, IOrgsApi orgs, CancellationToken ct)
    {
        var rows = Csv.Parse(req.Csv ?? "");
        if (rows.Count < 2)
        {
            return (null, null, TicketEndpoints.Invalid("csv", "The file needs a header row and at least one ticket."));
        }

        if (rows.Count - 1 > TicketImport.MaxRows)
        {
            return (null, null, TicketEndpoints.Invalid("csv", $"The file has {rows.Count - 1:N0} rows; the limit is {TicketImport.MaxRows:N0}. Split it into parts."));
        }

        var import = new TicketImport(await projects.GetStatusesAsync(projectId, ct), [.. (await projects.GetPeopleAsync(projectId, ct)).Where(p => p.Active)],
            await orgs.GetMembersAsync(ct), await projects.GetCustomFieldsAsync(projectId, ct));
        var last = req.Mapping is null ? await db.Imports.Where(i => i.ProjectId == projectId).OrderByDescending(i => i.At).Select(i => i.Mapping).FirstOrDefaultAsync(ct) : null;
        var mapping = req.Mapping ?? import.Suggest(rows[0], last is null ? null : JsonSerializer.Deserialize<Dictionary<string, string?>>(last));
        if (mapping.Length != rows[0].Length || mapping.Any(m => m is not null && import.Fields.All(f => f.Key != m)))
        {
            return (null, null, TicketEndpoints.Invalid("mapping", "Match each column to a field of this project, or to nothing."));
        }

        return (import, import.Read(rows, mapping), null);
    }
}
