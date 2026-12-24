using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Platform;
using Projects.Application;
using Projects.Domain;
using Tickets.Domain;
using Tickets.Infrastructure;

namespace Tickets.Application;

/// <summary>Fills the pre-computed tables behind the insights charts: <see cref="TicketFlow"/> per ticket and <see cref="FlowDay"/> per project and day.</summary>
/// <param name="db">The module database.</param>
/// <param name="projects">Projects module API.</param>
internal sealed class FlowRecorder(TicketsDbContext db, IProjectsApi projects)
{
    /// <summary>Days of cumulative flow worked out from the history when a project has none yet.</summary>
    private const int BackfillDays = 90;

    private sealed record Row(Guid Id, DateTimeOffset CreatedAt, Guid StatusId);

    /// <summary>Works one ticket out again after it was created or moved.</summary>
    /// <param name="ticketId">The ticket.</param>
    /// <param name="ct">Cancels the call.</param>
    public async Task RecordAsync(Guid ticketId, CancellationToken ct)
    {
        if (await db.Tickets.Where(t => t.Id == ticketId).Select(t => (Guid?)t.ProjectId).FirstOrDefaultAsync(ct) is { } projectId)
        {
            await WriteTicketsAsync(projectId, db.Tickets.Where(t => t.Id == ticketId), ct);
        }
    }

    /// <summary>Adds what is missing for one project: tickets without a row, days without a count, and today's count.</summary>
    /// <param name="projectId">The project.</param>
    /// <param name="ct">Cancels the call.</param>
    public async Task CatchUpAsync(Guid projectId, CancellationToken ct)
    {
        var all = db.Tickets.Where(t => t.ProjectId == projectId);
        await WriteTicketsAsync(projectId, all.Where(t => !db.TicketFlow.Any(f => f.TicketId == t.Id)), ct);

        var rules = await projects.GetSprintRulesAsync(projectId, ct);
        // The project's time zone may have changed since the ticket was finished.
        // Worked out here, not in SQL: browsers send zone names (Asia/Calcutta) that not every PostgreSQL build knows.
        var finished = await db.TicketFlow.Where(f => f.DoneAt != null && all.Any(t => t.Id == f.TicketId)).Select(f => new { f.TicketId, f.DoneAt, f.DoneDay }).ToListAsync(ct);
        foreach (var day in finished.Select(f => (f.TicketId, f.DoneDay, Day: Dates.DateIn(f.DoneAt!.Value, rules.TimeZone))).Where(f => f.DoneDay != f.Day).GroupBy(f => f.Day, f => f.TicketId))
        {
            var ids = day.ToList();
            await db.TicketFlow.Where(f => ids.Contains(f.TicketId)).ExecuteUpdateAsync(s => s.SetProperty(f => f.DoneDay, day.Key), ct);
        }

        var category = await CategoriesAsync(projectId, ct);
        var rows = await all.Select(t => new Row(t.Id, t.CreatedAt, t.StatusId)).ToListAsync(ct);
        var today = rules.Today;
        var last = await db.FlowDays.Where(d => d.ProjectId == projectId).MaxAsync(d => (DateOnly?)d.Day, ct);
        // The last day is worked out again: it was counted while it still ran.
        var from = last ?? (rows.Count == 0 ? today : Dates.DateIn(rows.Min(r => r.CreatedAt), rules.TimeZone));
        from = from < today.AddDays(-BackfillDays) ? today.AddDays(-BackfillDays) : from;
        if (from < today)
        {
            var moves = await MovesAsync(all, ct);
            var stays = rows.Select(r => FlowTimes.Stays(r.CreatedAt, category.Name(r.StatusId), moves[r.Id])
                .Select(s => (Day: Dates.DateIn(s.From, rules.TimeZone), Category: category.Of(s.Status) ?? StatusCategory.InProgress)).ToList()).ToList();
            for (var day = from; day < today; day = day.AddDays(1))
            {
                // At the end of the day a ticket is where its last stay that began by then put it.
                await WriteDayAsync(projectId, day, stays.Where(s => s[0].Day <= day).Select(s => s.Last(x => x.Day <= day).Category).ToList(), ct);
            }
        }

        await WriteDayAsync(projectId, today, rows.Select(r => category.Of(category.Name(r.StatusId)) ?? StatusCategory.ToDo).ToList(), ct);
    }

    /// <summary>Status moves per ticket, from the activity history.</summary>
    /// <param name="tickets">The tickets.</param>
    /// <param name="ct">Cancels the call.</param>
    public async Task<ILookup<Guid, StatusMove>> MovesAsync(IQueryable<Ticket> tickets, CancellationToken ct) =>
        (await db.Activity.FromSqlRaw("""SELECT * FROM tickets.activity WHERE changes @> '[{{"Field":"Status"}}]'""")
            .Where(a => tickets.Any(t => t.Id == a.TicketId)).Select(a => new { a.TicketId, a.Changes, a.At }).ToListAsync(ct))
        .SelectMany(a => a.Changes.Where(c => c.Field == "Status").Select(c => (a.TicketId, Move: new StatusMove(c.From, c.To, a.At))))
        .ToLookup(x => x.TicketId, x => x.Move);

    /// <summary>Status names and categories of a project.</summary>
    /// <param name="projectId">The project.</param>
    /// <param name="ct">Cancels the call.</param>
    public async Task<StatusNames> CategoriesAsync(Guid projectId, CancellationToken ct) => new(await projects.GetStatusesAsync(projectId, ct));

    /// <summary>Looks statuses up by id and by name (the history keeps names).</summary>
    /// <param name="statuses">The project's statuses.</param>
    public sealed class StatusNames(IReadOnlyList<StatusInfo> statuses)
    {
        private readonly Dictionary<Guid, string> _names = statuses.ToDictionary(s => s.Id, s => s.Name);
        private readonly Dictionary<string, StatusCategory> _categories =
            statuses.GroupBy(s => s.Name, StringComparer.OrdinalIgnoreCase).ToDictionary(g => g.Key, g => g.First().Category, StringComparer.OrdinalIgnoreCase);

        /// <summary>Name of a status.</summary>
        /// <param name="id">The status.</param>
        public string Name(Guid id) => _names.GetValueOrDefault(id, "—");

        /// <summary>Category of a status name. Verified counts as done, also in a workflow that files it under in progress.</summary>
        /// <param name="name">The name.</param>
        public StatusCategory? Of(string name) => QaStates.IsVerified(name) ? StatusCategory.Done : _categories.TryGetValue(name, out var c) ? c : null;
    }

    private async Task WriteTicketsAsync(Guid projectId, IQueryable<Ticket> tickets, CancellationToken ct)
    {
        var rows = await tickets.Select(t => new Row(t.Id, t.CreatedAt, t.StatusId)).ToListAsync(ct);
        if (rows.Count == 0)
        {
            return;
        }

        var category = await CategoriesAsync(projectId, ct);
        var zone = (await projects.GetSprintRulesAsync(projectId, ct)).TimeZone;
        var ids = rows.Select(r => r.Id).ToList();
        var moves = await MovesAsync(db.Tickets.Where(t => ids.Contains(t.Id)), ct);
        foreach (var r in rows)
        {
            var stays = FlowTimes.Stays(r.CreatedAt, category.Name(r.StatusId), moves[r.Id]);
            var (started, done) = FlowTimes.FirstTimes(stays, category.Of);
            var hours = JsonSerializer.Serialize(stays.Where(s => s.To is not null).GroupBy(s => s.Status, StringComparer.OrdinalIgnoreCase)
                .ToDictionary(g => g.Key, g => Math.Round(g.Sum(s => (s.To!.Value - s.From).TotalHours), 2)));
            DateOnly? day = done is { } d ? Dates.DateIn(d, zone) : null;
            // One statement: the event handler and the hourly job may meet on the same ticket. A first time, once written, stays,
            // also when the status is renamed or changes category later.
            await db.Database.ExecuteSqlAsync($"""
                INSERT INTO tickets.ticket_flow AS f (ticket_id, org_id, started_at, done_at, done_day, status_hours)
                VALUES ({r.Id}, {db.CurrentOrgId}, {started}, {done}, {day}, {hours}::jsonb)
                ON CONFLICT (ticket_id) DO UPDATE SET status_hours = excluded.status_hours,
                    started_at = COALESCE(f.started_at, excluded.started_at), done_at = COALESCE(f.done_at, excluded.done_at), done_day = COALESCE(f.done_day, excluded.done_day)
                """, ct);
        }
    }

    private Task WriteDayAsync(Guid projectId, DateOnly day, List<StatusCategory> tickets, CancellationToken ct)
    {
        int Count(StatusCategory c) => tickets.Count(x => x == c);
        return db.Database.ExecuteSqlAsync($"""
            INSERT INTO tickets.flow_days (project_id, day, org_id, to_do, in_progress, done)
            VALUES ({projectId}, {day}, {db.CurrentOrgId}, {Count(StatusCategory.ToDo)}, {Count(StatusCategory.InProgress)}, {Count(StatusCategory.Done)})
            ON CONFLICT (project_id, day) DO UPDATE SET to_do = excluded.to_do, in_progress = excluded.in_progress, done = excluded.done
            """, ct);
    }
}

/// <summary>Every hour: today's cumulative flow of every project, and whatever is missing (first run after the deploy, worker downtime).</summary>
/// <param name="services">Root service provider.</param>
internal sealed class FlowJob(IServiceProvider services) : IHourlyJob
{
    /// <inheritdoc />
    public Task RunAsync(DateTimeOffset now, CancellationToken ct) =>
        PerProject.RunAsync(services, q => q, (sp, projectId, ct2) => sp.GetRequiredService<FlowRecorder>().CatchUpAsync(projectId, ct2), ct);
}
