using Comments.Infrastructure;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Platform;
using Projects.Domain;

namespace Comments;

public static class CommentsModule
{
    public static IServiceCollection AddCommentsModule(this IServiceCollection services, string connectionString)
    {
        services.AddDbContext<CommentsDbContext>(o => o.UseNpgsql(connectionString,
            n => n.MigrationsHistoryTable("__ef_migrations", CommentsDbContext.SchemaName)));
        services.AddScoped<ModuleDbContext>(sp => sp.GetRequiredService<CommentsDbContext>());
        services.AddOutboxHandler<ProjectDeleted, DeleteProjectComments>();
        return services;
    }
}

internal sealed class DeleteProjectComments(CommentsDbContext db) : IOutboxHandler<ProjectDeleted>
{
    public Task HandleAsync(ProjectDeleted message, Guid messageId, CancellationToken ct) =>
        db.Comments.Where(c => c.ProjectId == message.ProjectId).ExecuteDeleteAsync(ct);
}
