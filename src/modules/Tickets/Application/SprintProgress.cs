using Microsoft.EntityFrameworkCore;
using Platform;
using Projects.Application;
using Projects.Domain;
using Tickets.Domain;
using Tickets.Infrastructure;

namespace Tickets.Application;

/// <summary>Remaining work of a sprint, and the daily burndown snapshot written from it.</summary>
public static class SprintProgress
{
    /// <summary>Ids of the project's Done statuses.</summary>
    /// <param name="statuses">The project's live statuses.</param>
    public static HashSet<Guid> DoneIds(IEnumerable<StatusInfo> statuses) =>
        statuses.Where(s => s.Category == StatusCategory.Done).Select(s => s.Id).ToHashSet();

    /// <summary>Points and hours of the sprint's tickets that are not Done.</summary>
    /// <param name="db">The module database.</param>
    /// <param name="sprintId">The sprint.</param>
    /// <param name="done">Done status ids.</param>
    /// <param name="ct">Cancels the request.</param>
    public static async Task<(decimal Points, decimal Hours)> RemainingAsync(TicketsDbContext db, Guid sprintId, HashSet<Guid> done, CancellationToken ct)
    {
        var open = await db.Tickets.Where(t => t.SprintId == sprintId && !done.Contains(t.StatusId))
            .Select(t => new { t.Points, t.Hours }).ToListAsync(ct);
        return (open.Sum(t => t.Points ?? 0), open.Sum(t => t.Hours ?? 0));
    }

    /// <summary>Writes (or overwrites) today's remaining work for the sprint. Call before SaveChanges.</summary>
    /// <param name="db">The module database.</param>
    /// <param name="sprint">The active sprint.</param>
    /// <param name="done">Done status ids.</param>
    /// <param name="today">Today in the project's time zone (SprintRules.Today).</param>
    /// <param name="ct">Cancels the request.</param>
    public static async Task SnapshotAsync(TicketsDbContext db, Sprint sprint, HashSet<Guid> done, DateOnly today, CancellationToken ct)
    {
        var all = await db.Tickets.Where(t => t.SprintId == sprint.Id).Select(t => new { t.StatusId, t.Points, t.Hours }).ToListAsync(ct);
        var open = all.Where(t => !done.Contains(t.StatusId)).ToList();
        var row = await db.SprintDays.FirstOrDefaultAsync(d => d.SprintId == sprint.Id && d.Day == today, ct);
        if (row is null)
        {
            row = new SprintDay { SprintId = sprint.Id, Day = today };
            db.SprintDays.Add(row);
        }

        row.RemainingPoints = open.Sum(t => t.Points ?? 0);
        row.RemainingHours = open.Sum(t => t.Hours ?? 0);
        row.TotalPoints = all.Sum(t => t.Points ?? 0);
        row.TotalHours = all.Sum(t => t.Hours ?? 0);
    }
}

/// <summary>Keeps the active sprint's burndown current: any ticket change in the project re-snapshots today (status, points, sprint moves).</summary>
internal sealed class BurndownRecorder(TicketsDbContext db, IProjectsApi projects) : IOutboxHandler<TicketChanged>
{
    /// <summary>Re-snapshots the active sprint of the changed ticket's project.</summary>
    /// <param name="message">The event payload.</param>
    /// <param name="messageId">Outbox message id (a replay just rewrites the same day).</param>
    /// <param name="ct">Cancels the request.</param>
    public async Task HandleAsync(TicketChanged message, Guid messageId, CancellationToken ct)
    {
        var projectId = await db.Tickets.Where(t => t.Id == message.TicketId).Select(t => (Guid?)t.ProjectId).FirstOrDefaultAsync(ct);
        var sprint = projectId is null ? null : await db.Sprints.FirstOrDefaultAsync(s => s.ProjectId == projectId && s.Status == SprintStatus.Active, ct);
        if (sprint is null)
        {
            return;
        }

        await SprintProgress.SnapshotAsync(db, sprint, SprintProgress.DoneIds(await projects.GetStatusesAsync(sprint.ProjectId, ct)),
            (await projects.GetSprintRulesAsync(sprint.ProjectId, ct)).Today, ct);
        await db.SaveChangesAsync(ct);
    }
}
