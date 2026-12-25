using Microsoft.EntityFrameworkCore;
using Platform;

namespace Tickets.Infrastructure;

/// <summary>Tickets the user reported or holds, time entries, private to-dos and watches. Deletion unassigns, renames time entries, deletes to-dos, plans and watches.</summary>
internal sealed class TicketsPersonalData(TicketsDbContext db) : IPersonalData
{
    public string Section => "work";

    public async Task<object> ExportAsync(Guid userId, CancellationToken ct) => new
    {
        tickets = await db.Tickets.IgnoreQueryFilters().Where(t => t.ReporterUserId == userId || t.AssigneeUserId == userId)
            .Select(t => new { t.ProjectId, t.Number, t.Title, reported = t.ReporterUserId == userId, assigned = t.AssigneeUserId == userId, t.CreatedAt }).ToListAsync(ct),
        time = await db.TimeEntries.IgnoreQueryFilters().Where(e => e.UserId == userId)
            .Select(e => new { e.TicketId, e.Day, e.Minutes, e.Note, e.CreatedAt }).ToListAsync(ct),
        todos = await db.Todos.IgnoreQueryFilters().Where(x => x.UserId == userId).Select(x => new { x.Title, x.DueDate, x.DoneAt, x.CreatedAt }).ToListAsync(ct),
        watching = await db.Watchers.IgnoreQueryFilters().Where(w => w.UserId == userId).Select(w => new { w.TicketId, w.Reviewer }).ToListAsync(ct),
        standups = await db.Standups.IgnoreQueryFilters().Where(x => x.UserId == userId).Select(x => new { x.Day, x.Done, x.Next, x.Blockers, x.PostedAt }).ToListAsync(ct),
        filters = await db.SavedViews.IgnoreQueryFilters().Where(v => v.OwnerUserId == userId).Select(v => new { v.Name, v.Query, v.Shared, v.CreatedAt }).ToListAsync(ct),
    };

    public async Task EraseAsync(Guid userId, CancellationToken ct)
    {
        await db.Tickets.IgnoreQueryFilters().Where(t => t.AssigneeUserId == userId).ExecuteUpdateAsync(s => s.SetProperty(t => t.AssigneeUserId, (Guid?)null), ct);
        await db.Activity.IgnoreQueryFilters().Where(a => a.ActorUserId == userId)
            .ExecuteUpdateAsync(s => s.SetProperty(a => a.ActorName, PersonalData.DeletedName).SetProperty(a => a.ActorUserId, (Guid?)null), ct);
        await db.TimeEntries.IgnoreQueryFilters().Where(e => e.UserId == userId).ExecuteUpdateAsync(s => s.SetProperty(e => e.UserName, PersonalData.DeletedName), ct);
        await db.Timers.IgnoreQueryFilters().Where(t => t.UserId == userId).ExecuteDeleteAsync(ct);
        await db.Todos.IgnoreQueryFilters().Where(x => x.UserId == userId).ExecuteDeleteAsync(ct);
        await db.DashboardLayouts.IgnoreQueryFilters().Where(x => x.UserId == userId).ExecuteDeleteAsync(ct);
        await db.SavedViews.IgnoreQueryFilters().Where(v => v.OwnerUserId == userId && !v.Shared).ExecuteDeleteAsync(ct);
        await db.Database.ExecuteSqlAsync($"UPDATE tickets.saved_views SET shared_with = array_remove(shared_with, {userId}) WHERE {userId} = ANY(shared_with)", ct);
        await db.MyDayPlans.IgnoreQueryFilters().Where(x => x.UserId == userId).ExecuteDeleteAsync(ct);
        await db.Watchers.IgnoreQueryFilters().Where(x => x.UserId == userId).ExecuteDeleteAsync(ct);
        await db.Standups.IgnoreQueryFilters().Where(x => x.UserId == userId).ExecuteDeleteAsync(ct);
        await db.TestResults.IgnoreQueryFilters().Where(x => x.ByUserId == userId).ExecuteUpdateAsync(s => s.SetProperty(x => x.ByName, PersonalData.DeletedName), ct);
    }
}
