using Microsoft.EntityFrameworkCore;
using Projects.Application;
using Tickets.Infrastructure;

namespace Tickets.Application;

/// <summary>A ticket summary for other modules.</summary>
/// <param name="Id">Ticket id.</param>
/// <param name="ProjectId">The project.</param>
/// <param name="Number">Ticket number in its project.</param>
/// <param name="Title">Ticket title.</param>
/// <param name="AssigneeUserId">Assignee.</param>
public sealed record TicketRef(Guid Id, Guid ProjectId, int Number, string Title, Guid? AssigneeUserId);

/// <summary>Public face of Tickets for other modules (Comments). Tenant-filtered like every query.</summary>
public interface ITicketsApi
{
    /// <summary>A ticket's id, project, number, title and assignee; null if not found in this org.</summary>
    /// <param name="ticketId">The ticket.</param>
    /// <param name="ct">Cancels the request.</param>
    Task<TicketRef?> GetAsync(Guid ticketId, CancellationToken ct = default);

    /// <summary>Summaries of several tickets (missing ones are left out).</summary>
    /// <param name="ticketIds">The tickets.</param>
    /// <param name="ct">Cancels the request.</param>
    Task<IReadOnlyList<TicketRef>> GetManyAsync(IReadOnlyCollection<Guid> ticketIds, CancellationToken ct = default);

    /// <summary>Adds the user as a watcher (no-op if they already watch). Comments calls it when someone comments (FR-4.6).</summary>
    /// <param name="ticketId">The ticket.</param>
    /// <param name="userId">The user.</param>
    /// <param name="ct">Cancels the request.</param>
    Task WatchAsync(Guid ticketId, Guid userId, CancellationToken ct = default);

    /// <summary>Writes every ticket of a project as CSV, with its custom fields (FR-12.3).</summary>
    /// <param name="projectId">The project.</param>
    /// <param name="to">Where the file goes; stays open.</param>
    /// <param name="ct">Cancels the export.</param>
    Task ExportCsvAsync(Guid projectId, Stream to, CancellationToken ct = default);
}

internal sealed class TicketsApi(TicketsDbContext db, IProjectsApi projects) : ITicketsApi
{
    /// <summary>Reads the ticket summary.</summary>
    /// <param name="ticketId">The ticket.</param>
    /// <param name="ct">Cancels the request.</param>
    public Task<TicketRef?> GetAsync(Guid ticketId, CancellationToken ct = default) =>
        db.Tickets.Where(t => t.Id == ticketId)
            .Select(t => new TicketRef(t.Id, t.ProjectId, t.Number, t.Title, t.AssigneeUserId))
            .FirstOrDefaultAsync(ct);

    /// <summary>Reads several ticket summaries.</summary>
    /// <param name="ticketIds">The tickets.</param>
    /// <param name="ct">Cancels the request.</param>
    public async Task<IReadOnlyList<TicketRef>> GetManyAsync(IReadOnlyCollection<Guid> ticketIds, CancellationToken ct = default) =>
        await db.Tickets.Where(t => ticketIds.Contains(t.Id))
            .Select(t => new TicketRef(t.Id, t.ProjectId, t.Number, t.Title, t.AssigneeUserId))
            .ToListAsync(ct);

    /// <inheritdoc />
    public Task ExportCsvAsync(Guid projectId, Stream to, CancellationToken ct = default) => TicketExport.CsvAsync(db, projects, projectId, to, ct);

    /// <summary>Adds the watcher row.</summary>
    /// <param name="ticketId">The ticket.</param>
    /// <param name="userId">The user.</param>
    /// <param name="ct">Cancels the request.</param>
    public Task WatchAsync(Guid ticketId, Guid userId, CancellationToken ct = default) => db.WatchAsync(ticketId, userId, ct);
}
