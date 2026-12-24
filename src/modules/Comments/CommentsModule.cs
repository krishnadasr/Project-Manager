using Comments.Infrastructure;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Platform;
using Projects.Domain;

namespace Comments;

public static class CommentsModule
{
    /// <summary>Registers the Comments DbContext and its project-deleted handler.</summary>
    /// <param name="services">The DI container to add to.</param>
    /// <param name="connectionString">PostgreSQL connection string.</param>
    public static IServiceCollection AddCommentsModule(this IServiceCollection services, string connectionString)
    {
        services.AddDbContext<CommentsDbContext>(o => o.UseNpgsql(connectionString,
            n => n.MigrationsHistoryTable("__ef_migrations", CommentsDbContext.SchemaName)));
        services.AddScoped<ModuleDbContext>(sp => sp.GetRequiredService<CommentsDbContext>());
        services.AddScoped<IPersonalData, Comments.Infrastructure.CommentsPersonalData>();
        services.AddOutboxHandler<ProjectDeleted, DeleteProjectComments>();
        services.AddScoped<ISearchSource, Comments.Application.CommentSearch>();
        services.AddOutboxHandler<Tickets.Domain.TicketsMoved, MoveTicketComments>();
        services.AddOutboxHandler<Tickets.Domain.TicketsDeleted, DeleteTicketComments>();
        services.AddScoped<IProjectExportPart, CommentsExport>();
        return services;
    }
}

internal sealed class MoveTicketComments(CommentsDbContext db) : IOutboxHandler<Tickets.Domain.TicketsMoved>
{
    /// <summary>Comments follow a ticket moved to another project (so deleting the old project keeps them).</summary>
    /// <param name="message">The event payload.</param>
    /// <param name="messageId">Outbox message id (a replay sets the same value).</param>
    /// <param name="ct">Cancels the request.</param>
    public Task HandleAsync(Tickets.Domain.TicketsMoved message, Guid messageId, CancellationToken ct) =>
        db.Comments.Where(c => message.TicketIds.Contains(c.TicketId)).ExecuteUpdateAsync(s => s.SetProperty(c => c.ProjectId, message.ToProjectId), ct);
}

internal sealed class DeleteTicketComments(CommentsDbContext db) : IOutboxHandler<Tickets.Domain.TicketsDeleted>
{
    /// <summary>Deletes the comments of deleted tickets (import undo).</summary>
    /// <param name="message">The event.</param>
    /// <param name="messageId">Outbox message id.</param>
    /// <param name="ct">Cancels the handler.</param>
    public Task HandleAsync(Tickets.Domain.TicketsDeleted message, Guid messageId, CancellationToken ct) =>
        db.Comments.Where(c => message.TicketIds.Contains(c.TicketId)).ExecuteDeleteAsync(ct);
}

/// <summary>Comments' part of the JSON export.</summary>
internal sealed class CommentsExport(CommentsDbContext db) : IProjectExportPart
{
    /// <inheritdoc />
    public string Section => "comments";

    /// <inheritdoc />
    public Task<object> ExportAsync(Guid projectId, CancellationToken ct) =>
        Task.FromResult<object>(db.Comments.AsNoTracking().Where(c => c.ProjectId == projectId && c.DeletedAt == null).OrderBy(c => c.CreatedAt).Rows());
}

internal sealed class DeleteProjectComments(CommentsDbContext db) : IOutboxHandler<ProjectDeleted>
{
    /// <summary>Deletes every comment of a deleted project.</summary>
    /// <param name="message">The event payload.</param>
    /// <param name="messageId">Outbox message id (used to skip replays).</param>
    /// <param name="ct">Cancels the request.</param>
    public Task HandleAsync(ProjectDeleted message, Guid messageId, CancellationToken ct) =>
        db.Comments.Where(c => c.ProjectId == message.ProjectId).ExecuteDeleteAsync(ct);
}
