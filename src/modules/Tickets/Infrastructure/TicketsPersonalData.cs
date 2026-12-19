using Microsoft.EntityFrameworkCore;
using Platform;

namespace Tickets.Infrastructure;

/// <summary>Tickets the user reported or holds, and their time entries. Deletion unassigns them and renames their time entries.</summary>
internal sealed class TicketsPersonalData(TicketsDbContext db) : IPersonalData
{
    public string Section => "work";

    public async Task<object> ExportAsync(Guid userId, CancellationToken ct) => new
    {
        tickets = await db.Tickets.IgnoreQueryFilters().Where(t => t.ReporterUserId == userId || t.AssigneeUserId == userId)
            .Select(t => new { t.ProjectId, t.Number, t.Title, reported = t.ReporterUserId == userId, assigned = t.AssigneeUserId == userId, t.CreatedAt }).ToListAsync(ct),
        time = await db.TimeEntries.IgnoreQueryFilters().Where(e => e.UserId == userId)
            .Select(e => new { e.TicketId, e.Day, e.Minutes, e.Note, e.CreatedAt }).ToListAsync(ct),
    };

    public async Task EraseAsync(Guid userId, CancellationToken ct)
    {
        await db.Tickets.IgnoreQueryFilters().Where(t => t.AssigneeUserId == userId).ExecuteUpdateAsync(s => s.SetProperty(t => t.AssigneeUserId, (Guid?)null), ct);
        await db.TimeEntries.IgnoreQueryFilters().Where(e => e.UserId == userId).ExecuteUpdateAsync(s => s.SetProperty(e => e.UserName, PersonalData.DeletedName), ct);
        await db.Timers.IgnoreQueryFilters().Where(t => t.UserId == userId).ExecuteDeleteAsync(ct);
    }
}
