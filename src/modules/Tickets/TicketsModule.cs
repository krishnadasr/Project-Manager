using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Platform;
using Projects.Domain;
using Tickets.Application;
using Tickets.Domain;
using Tickets.Infrastructure;

namespace Tickets;

public static class TicketsModule
{
    public static IServiceCollection AddTicketsModule(this IServiceCollection services, string connectionString)
    {
        services.AddDbContext<TicketsDbContext>(o => o.UseNpgsql(connectionString,
            n => n.MigrationsHistoryTable("__ef_migrations", TicketsDbContext.SchemaName)));
        services.AddScoped<ModuleDbContext>(sp => sp.GetRequiredService<TicketsDbContext>());
        services.AddScoped<ITicketsApi, TicketsApi>();
        services.AddScoped<WorkQueries>();
        services.AddScoped<DashboardQueries>();
        services.AddOutboxHandler<TicketCreated, ActivityWriter>();
        services.AddOutboxHandler<TicketChanged, ActivityWriter>();
        services.AddOutboxHandler<StatusDeleted, MoveTicketsOffDeletedStatus>();
        services.AddOutboxHandler<ProjectDeleted, DeleteProjectTickets>();
        return services;
    }
}

/// <summary>Builds the activity log from ticket events; the message id makes replays harmless.</summary>
internal sealed class ActivityWriter(TicketsDbContext db) : IOutboxHandler<TicketCreated>, IOutboxHandler<TicketChanged>
{
    public Task HandleAsync(TicketCreated message, Guid messageId, CancellationToken ct) =>
        WriteAsync(new TicketActivity { Id = messageId, TicketId = message.TicketId, ActorName = message.ActorName, Kind = "Created", At = message.At }, ct);

    public Task HandleAsync(TicketChanged message, Guid messageId, CancellationToken ct) =>
        WriteAsync(new TicketActivity { Id = messageId, TicketId = message.TicketId, ActorName = message.ActorName, Kind = "Changed", Changes = message.Changes, At = message.At }, ct);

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
    public Task HandleAsync(StatusDeleted message, Guid messageId, CancellationToken ct) =>
        db.Tickets.Where(t => t.ProjectId == message.ProjectId && t.StatusId == message.FromStatusId)
            .ExecuteUpdateAsync(s => s.SetProperty(t => t.StatusId, message.ToStatusId), ct);
}

internal sealed class DeleteProjectTickets(TicketsDbContext db) : IOutboxHandler<ProjectDeleted>
{
    public async Task HandleAsync(ProjectDeleted message, Guid messageId, CancellationToken ct)
    {
        var ids = db.Tickets.Where(t => t.ProjectId == message.ProjectId).Select(t => t.Id);
        await db.Activity.Where(a => ids.Contains(a.TicketId)).ExecuteDeleteAsync(ct);
        await db.Tickets.Where(t => t.ProjectId == message.ProjectId).ExecuteDeleteAsync(ct);
        await db.Counters.Where(c => c.ProjectId == message.ProjectId).ExecuteDeleteAsync(ct);
    }
}
