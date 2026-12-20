using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Platform;
using Projects.Application;
using Projects.Domain;
using Tickets.Domain;
using Tickets.Infrastructure;

namespace Tickets.Application;

/// <summary>Gathers a project's numbers, runs <see cref="HealthScore"/> and stores today's row in tickets.project_health.</summary>
public sealed class HealthCalculator(TicketsDbContext db, IProjectsApi projects)
{
    /// <summary>Recomputes and saves today's health row (project time zone).</summary>
    /// <param name="projectId">The project.</param>
    /// <param name="ct">Cancels the request.</param>
    public async Task<ProjectHealth> RecomputeAsync(Guid projectId, CancellationToken ct)
    {
        var rules = await projects.GetSprintRulesAsync(projectId, ct);
        var result = HealthScore.Compute(await InputAsync(projectId, rules, ct));
        var today = rules.Today;
        var row = await db.ProjectHealth.FirstOrDefaultAsync(h => h.ProjectId == projectId && h.Day == today, ct);
        if (row is null)
        {
            row = new ProjectHealth { ProjectId = projectId, Day = today, Band = result.Band };
            db.ProjectHealth.Add(row);
        }

        row.Score = result.Score;
        row.Band = result.Band;
        row.Lines = [.. result.Lines];
        row.ComputedAt = DateTimeOffset.UtcNow;
        await db.SaveChangesAsync(ct);
        return row;
    }

    /// <summary>The inputs of the score, read from tickets, the active sprint and the activity log.</summary>
    /// <param name="projectId">The project.</param>
    /// <param name="rules">Its sprint settings (estimates, calendar, time zone).</param>
    /// <param name="ct">Cancels the request.</param>
    private async Task<HealthInput> InputAsync(Guid projectId, SprintRules rules, CancellationToken ct)
    {
        var statuses = await projects.GetStatusesAsync(projectId, ct);
        var done = SprintProgress.DoneIds(statuses);
        var doneNames = statuses.Where(s => s.Category == StatusCategory.Done).Select(s => s.Name).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var hours = rules.Estimates == Estimates.HoursOnly;
        var now = DateTimeOffset.UtcNow;
        var tickets = await db.Tickets.Where(t => t.ProjectId == projectId)
            .Select(t => new { t.Id, t.StatusId, t.SprintId, t.Points, t.Hours, t.BlockedAt, t.CreatedAt }).ToListAsync(ct);
        var open = tickets.Where(t => !done.Contains(t.StatusId)).ToList();
        decimal Work(decimal? points, decimal? h) => (hours ? h : points) ?? 0;

        decimal committed = 0, ideal = 0, actual = 0, added = 0;
        var sprint = await db.Sprints.AsNoTracking().FirstOrDefaultAsync(s => s.ProjectId == projectId && s.Status == SprintStatus.Active, ct);
        if (sprint is not null)
        {
            committed = (hours ? sprint.CommittedHours : sprint.CommittedPoints) ?? 0;
            var today = rules.Today;
            ideal = today < sprint.StartDate ? committed
                : today > sprint.EndDate ? 0
                : SprintCalendar.Ideal(committed, sprint.StartDate, sprint.EndDate, rules.WorkingDays, rules.Holidays).First(d => d.Day == today).Remaining;
            actual = open.Where(t => t.SprintId == sprint.Id).Sum(t => Work(t.Points, t.Hours));

            // Added after start = created into the sprint, or moved in ("Sprint" activity to its name), after it started.
            var since = sprint.StartedAt ?? now;
            var inSprint = tickets.Where(t => t.SprintId == sprint.Id).ToList();
            var ids = inSprint.Select(t => t.Id).ToList();
            var movedIn = (await db.Activity.Where(a => ids.Contains(a.TicketId) && a.At > since && a.Kind == "Changed")
                    .Select(a => new { a.TicketId, a.Changes }).ToListAsync(ct))
                .Where(a => a.Changes.Any(c => c.Field == "Sprint" && c.To == sprint.Name)).Select(a => a.TicketId).ToHashSet();
            added = inSprint.Where(t => t.CreatedAt > since || movedIn.Contains(t.Id)).Sum(t => Work(t.Points, t.Hours));
        }

        // Verified = moved into Done from an open status (Verified → Done counts once); reopened = moved into Reopened or out of Done (FR-14.4).
        var from = now.AddDays(-HealthConfig.ReopenWindowDays);
        var moves = (await db.Activity
                .Where(a => a.At >= from && a.Kind == "Changed" && db.Tickets.Any(t => t.Id == a.TicketId && t.ProjectId == projectId))
                .Select(a => a.Changes).ToListAsync(ct))
            .SelectMany(c => c).Where(c => c.Field == "Status").ToList();
        bool IsDone(string? name) => name is not null && doneNames.Contains(name);
        var verified = moves.Count(c => IsDone(c.To) && !IsDone(c.From));
        var reopened = moves.Count(c => (IsDone(c.From) && !IsDone(c.To)) || (c.To is not null && QaStates.IsReopened(c.To)));

        var blockedLong = open.Count(t => t.BlockedAt is { } at && now - at > HealthConfig.BlockedLongerThan);
        return new HealthInput(sprint is not null, open.Count, committed, ideal, actual, blockedLong, verified, reopened, added);
    }
}

/// <summary>Recomputes the project's health on every ticket and sprint event (the worker runs it, never the request).</summary>
internal sealed class HealthRecorder(TicketsDbContext db, HealthCalculator health)
    : IOutboxHandler<TicketCreated>, IOutboxHandler<TicketChanged>, IOutboxHandler<SprintChanged>
{
    /// <summary>A ticket was created.</summary>
    /// <param name="message">The event payload.</param>
    /// <param name="messageId">Outbox message id (a replay just recomputes).</param>
    /// <param name="ct">Cancels the request.</param>
    public Task HandleAsync(TicketCreated message, Guid messageId, CancellationToken ct) => health.RecomputeAsync(message.ProjectId, ct);

    /// <summary>A ticket changed.</summary>
    /// <param name="message">The event payload.</param>
    /// <param name="messageId">Outbox message id (a replay just recomputes).</param>
    /// <param name="ct">Cancels the request.</param>
    public async Task HandleAsync(TicketChanged message, Guid messageId, CancellationToken ct)
    {
        if (await db.Tickets.Where(t => t.Id == message.TicketId).Select(t => (Guid?)t.ProjectId).FirstOrDefaultAsync(ct) is { } projectId)
        {
            await health.RecomputeAsync(projectId, ct);
        }
    }

    /// <summary>A sprint started or completed.</summary>
    /// <param name="message">The event payload.</param>
    /// <param name="messageId">Outbox message id (a replay just recomputes).</param>
    /// <param name="ct">Cancels the request.</param>
    public Task HandleAsync(SprintChanged message, Guid messageId, CancellationToken ct) => health.RecomputeAsync(message.ProjectId, ct);
}

/// <summary>Nightly pass: every project with tickets that has no row for its own "today" yet gets one (blocker ages move with the clock).</summary>
public static class HealthNightly
{
    /// <summary>One pass over every org. Returns rows written.</summary>
    /// <param name="services">Root service provider.</param>
    /// <param name="ct">Cancels the pass.</param>
    public static async Task<int> RunAsync(IServiceProvider services, CancellationToken ct = default)
    {
        List<(Guid OrgId, Guid ProjectId)> projects;
        await using (var scope = services.CreateAsyncScope())
        {
            projects = (await scope.ServiceProvider.GetRequiredService<TicketsDbContext>().Tickets.IgnoreQueryFilters()
                .Select(t => new { t.OrgId, t.ProjectId }).Distinct().ToListAsync(ct)).Select(p => (p.OrgId, p.ProjectId)).ToList();
        }

        var written = 0;
        foreach (var (orgId, projectId) in projects)
        {
            await using var scope = services.CreateAsyncScope();
            using var asOrg = scope.ServiceProvider.GetRequiredService<TenantContext>().Use(orgId);
            try
            {
                var rules = await scope.ServiceProvider.GetRequiredService<IProjectsApi>().GetSprintRulesAsync(projectId, ct);
                var db = scope.ServiceProvider.GetRequiredService<TicketsDbContext>();
                if (!await db.ProjectHealth.AnyAsync(h => h.ProjectId == projectId && h.Day == rules.Today, ct))
                {
                    await scope.ServiceProvider.GetRequiredService<HealthCalculator>().RecomputeAsync(projectId, ct);
                    written++;
                }
            }
            catch (InvalidOperationException)
            {
                // A project deleted between the listing and now: skip it, the rest still run.
            }
        }

        return written;
    }
}

/// <summary>Runs <see cref="HealthNightly"/> every hour, next to the outbox worker; each project rolls over at its own midnight.</summary>
public sealed partial class HealthNightlyWorker(IServiceProvider services, ILogger<HealthNightlyWorker> log) : BackgroundService
{
    /// <summary>Checks once an hour until the host stops.</summary>
    /// <param name="stoppingToken">Signals host shutdown.</param>
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                await HealthNightly.RunAsync(services, stoppingToken);
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                LogFailed(ex);
            }

            await Task.Delay(TimeSpan.FromHours(1), stoppingToken);
        }
    }

    [LoggerMessage(LogLevel.Error, "Nightly health pass failed")]
    private partial void LogFailed(Exception ex);
}
