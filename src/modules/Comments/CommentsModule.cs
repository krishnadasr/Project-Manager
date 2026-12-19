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
        return services;
    }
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
