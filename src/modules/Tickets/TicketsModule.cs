using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Orgs.Application;
using Platform;
using Projects.Application;
using Projects.Domain;
using Tickets.Application;
using Tickets.Domain;
using Tickets.Infrastructure;

namespace Tickets;

public static class TicketsModule
{
    /// <summary>Registers the Tickets DbContext, the module API, My Day/dashboard queries and the ticket event handlers.</summary>
    /// <param name="services">The DI container to add to.</param>
    /// <param name="connectionString">PostgreSQL connection string.</param>
    public static IServiceCollection AddTicketsModule(this IServiceCollection services, string connectionString)
    {
        services.AddDbContext<TicketsDbContext>(o => o.UseNpgsql(connectionString,
            n => n.MigrationsHistoryTable("__ef_migrations", TicketsDbContext.SchemaName)));
        services.AddScoped<ModuleDbContext>(sp => sp.GetRequiredService<TicketsDbContext>());
        services.AddScoped<IPersonalData, Tickets.Infrastructure.TicketsPersonalData>();
        services.AddScoped<ITicketsApi, TicketsApi>();
        services.AddScoped<ISearchSource, TicketSearch>();
        services.AddScoped<WorkQueries>();
        services.AddScoped<DashboardQueries>();
        services.AddScoped<WorkloadQueries>();
        services.AddScoped<InsightQueries>();
        services.AddScoped<FlowRecorder>();
        services.AddScoped<SampleSeeder>();
        services.AddSingleton<IHourlyJob, FlowJob>();
        services.AddOptions<SuggestionWeights>().BindConfiguration("Suggestions");
        services.AddScoped<IProjectExportPart, TicketsExport>();
        services.AddOutboxHandler<TicketCreated, ActivityWriter>();
        services.AddOutboxHandler<TicketChanged, ActivityWriter>();
        services.AddOutboxHandler<TicketChanged, BurndownRecorder>();
        services.AddScoped<HealthCalculator>();
        services.AddOutboxHandler<TicketCreated, HealthRecorder>();
        services.AddOutboxHandler<TicketChanged, HealthRecorder>();
        services.AddOutboxHandler<SprintChanged, HealthRecorder>();
        services.AddOutboxHandler<StatusDeleted, MoveTicketsOffDeletedStatus>();
        services.AddOutboxHandler<ProjectDeleted, DeleteProjectTickets>();
        services.AddOptions<ReadinessThresholds>().BindConfiguration("Qa:Readiness");
        services.AddSingleton<IHourlyJob, EscalationJob>();
        services.AddSingleton<IHourlyJob, DueReminderJob>();
        // FR-15 Git (GitHub App). Plain HttpClient + built-in crypto; tokens live only in memory.
        services.AddMemoryCache();
        services.AddHttpClient(GitHubProvider.Client, GitHubProvider.Configure);
        services.AddScoped<IGitProvider, GitHubProvider>();
        services.AddScoped<GitSync>();
        services.AddOutboxHandler<GitDeliveryReceived, GitDeliveryHandler>();
        services.AddOutboxHandler<GitRepoLinked, GitRepoLinkedHandler>();
        services.AddOutboxHandler<ProjectCreated, GitAutomationDefaults>();
        services.AddSingleton<IHourlyJob, GitReconcileJob>();
        return services;
    }
}

/// <summary>Builds the activity log from ticket events; the message id makes replays harmless.</summary>
internal sealed class ActivityWriter(TicketsDbContext db, FlowRecorder flow, IProjectsApi projects, IOrgsApi orgs) : IOutboxHandler<TicketCreated>, IOutboxHandler<TicketChanged>
{
    /// <summary>Logs a "Created" activity entry.</summary>
    /// <param name="message">The event payload.</param>
    /// <param name="messageId">Outbox message id (used to skip replays).</param>
    /// <param name="ct">Cancels the request.</param>
    public async Task HandleAsync(TicketCreated message, Guid messageId, CancellationToken ct)
    {
        await WriteAsync(new TicketActivity { Id = messageId, TicketId = message.TicketId, ActorName = message.ActorName, ActorUserId = message.ActorUserId, Kind = "Created", At = message.At }, ct);
        await flow.RecordAsync(message.TicketId, ct);
        if (await projects.GetKeyAsync(message.ProjectId, ct) is not null && !(await projects.GetSprintRulesAsync(message.ProjectId, ct)).IsSample)
        {
            await orgs.RecordActivationAsync(Activation.FirstTicketCreated, ct);
        }
    }

    /// <summary>Logs a "Changed" activity entry with the field changes.</summary>
    /// <param name="message">The event payload.</param>
    /// <param name="messageId">Outbox message id (used to skip replays).</param>
    /// <param name="ct">Cancels the request.</param>
    public async Task HandleAsync(TicketChanged message, Guid messageId, CancellationToken ct)
    {
        // FR-15.5: every status move passes here, so this is the one place that stamps the first move to Verified.
        if (message.Changes.Any(c => c.Field == "Status" && c.To is { } to && QaStates.IsVerified(to)))
        {
            await db.Tickets.Where(t => t.Id == message.TicketId && t.VerifiedAt == null).ExecuteUpdateAsync(s => s.SetProperty(t => t.VerifiedAt, message.At), ct);
        }

        await WriteAsync(new TicketActivity { Id = messageId, TicketId = message.TicketId, ActorName = message.ActorName, ActorUserId = message.ActorUserId, Kind = "Changed", Changes = message.Changes, At = message.At }, ct);
        if (message.Changes.Any(c => c.Field == "Status"))
        {
            await flow.RecordAsync(message.TicketId, ct);
        }
    }

    /// <summary>Adds the entry unless it was already written (replayed message).</summary>
    /// <param name="entry">The activity row (its id is the message id).</param>
    /// <param name="ct">Cancels the request.</param>
    private async Task WriteAsync(TicketActivity entry, CancellationToken ct)
    {
        if (!await db.Activity.AnyAsync(a => a.Id == entry.Id, ct))
        {
            db.Activity.Add(entry);
            await db.SaveChangesAsync(ct);
        }
    }
}

internal sealed class MoveTicketsOffDeletedStatus(TicketsDbContext db) : IOutboxHandler<StatusDeleted>
{
    /// <summary>Moves tickets off a deleted status to the status picked in the workflow editor.</summary>
    /// <param name="message">The event payload.</param>
    /// <param name="messageId">Outbox message id (used to skip replays).</param>
    /// <param name="ct">Cancels the request.</param>
    public Task HandleAsync(StatusDeleted message, Guid messageId, CancellationToken ct) =>
        db.Tickets.Where(t => t.ProjectId == message.ProjectId && t.StatusId == message.FromStatusId)
            .ExecuteUpdateAsync(s => s.SetProperty(t => t.StatusId, message.ToStatusId), ct);
}

internal sealed class DeleteProjectTickets(TicketsDbContext db) : IOutboxHandler<ProjectDeleted>
{
    /// <summary>Deletes a deleted project's sprints, milestones, QA cases and runs, tickets (with links, checklists, watchers, old keys), activity and number counter.</summary>
    /// <param name="message">The event payload.</param>
    /// <param name="messageId">Outbox message id (used to skip replays).</param>
    /// <param name="ct">Cancels the request.</param>
    public async Task HandleAsync(ProjectDeleted message, Guid messageId, CancellationToken ct)
    {
        var ids = db.Tickets.Where(t => t.ProjectId == message.ProjectId).Select(t => t.Id);
        var sprintIds = db.Sprints.Where(s => s.ProjectId == message.ProjectId).Select(s => s.Id);
        await db.SprintDays.Where(d => sprintIds.Contains(d.SprintId)).ExecuteDeleteAsync(ct);
        await db.Sprints.Where(s => s.ProjectId == message.ProjectId).ExecuteDeleteAsync(ct);
        await db.KeyAliases.Where(a => a.ProjectId == message.ProjectId).ExecuteDeleteAsync(ct);
        await db.Milestones.Where(m => m.ProjectId == message.ProjectId).ExecuteDeleteAsync(ct);
        var runIds = db.TestRuns.Where(r => r.ProjectId == message.ProjectId).Select(r => r.Id);
        await db.TestResults.Where(r => runIds.Contains(r.RunId)).ExecuteDeleteAsync(ct);
        await db.TestRuns.Where(r => r.ProjectId == message.ProjectId).ExecuteDeleteAsync(ct);
        await db.TestCases.Where(c => c.ProjectId == message.ProjectId).ExecuteDeleteAsync(ct);
        await db.TestSuites.Where(c => c.ProjectId == message.ProjectId).ExecuteDeleteAsync(ct);
        await db.TimeEntries.Where(e => e.ProjectId == message.ProjectId).ExecuteDeleteAsync(ct);
        await db.Timers.Where(x => x.ProjectId == message.ProjectId).ExecuteDeleteAsync(ct);
        await db.ProjectHealth.Where(h => h.ProjectId == message.ProjectId).ExecuteDeleteAsync(ct);
        await db.FlowDays.Where(d => d.ProjectId == message.ProjectId).ExecuteDeleteAsync(ct);
        await db.Imports.Where(i => i.ProjectId == message.ProjectId).ExecuteDeleteAsync(ct);
        await db.Labels.Where(l => l.ProjectId == message.ProjectId).ExecuteDeleteAsync(ct);
        // A filter over several projects goes on with the others.
        foreach (var view in await db.SavedViews.Where(v => v.ProjectId == message.ProjectId || v.AlsoProjectIds.Contains(message.ProjectId)).ToListAsync(ct))
        {
            List<Guid> left = [.. view.AlsoProjectIds.Prepend(view.ProjectId).Where(id => id != message.ProjectId)];
            if (left.Count == 0)
            {
                db.SavedViews.Remove(view);
                continue;
            }

            (view.ProjectId, view.AlsoProjectIds) = (left[0], left[1..]);
        }

        await db.SaveChangesAsync(ct);
        await db.DeleteTicketsAsync(ids, ct);
        await db.Counters.Where(c => c.ProjectId == message.ProjectId).ExecuteDeleteAsync(ct);
        await db.GitAutomations.Where(a => a.ProjectId == message.ProjectId).ExecuteDeleteAsync(ct);
        await db.GitRepoLinks.Where(l => l.ProjectId == message.ProjectId).ExecuteDeleteAsync(ct);
    }
}
