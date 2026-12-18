using Microsoft.EntityFrameworkCore;
using Tickets.Infrastructure;

namespace Tickets.Application;

public sealed record TicketRef(Guid Id, Guid ProjectId, int Number, string Title, Guid? AssigneeUserId);

/// <summary>Public face of Tickets for other modules (Comments). Tenant-filtered like every query.</summary>
public interface ITicketsApi
{
    Task<TicketRef?> GetAsync(Guid ticketId, CancellationToken ct = default);
}

internal sealed class TicketsApi(TicketsDbContext db) : ITicketsApi
{
    public Task<TicketRef?> GetAsync(Guid ticketId, CancellationToken ct = default) =>
        db.Tickets.Where(t => t.Id == ticketId)
            .Select(t => new TicketRef(t.Id, t.ProjectId, t.Number, t.Title, t.AssigneeUserId))
            .FirstOrDefaultAsync(ct);
}
