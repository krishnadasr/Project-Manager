using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Platform;
using Projects.Infrastructure;

namespace Projects;

public static class ProjectsModule
{
    public static IServiceCollection AddProjectsModule(this IServiceCollection services, string connectionString)
    {
        services.AddDbContext<ProjectsDbContext>(o => o.UseNpgsql(connectionString,
            n => n.MigrationsHistoryTable("__ef_migrations", ProjectsDbContext.SchemaName)));
        // Lets hosts (migrations, outbox worker) loop over every module's context.
        services.AddScoped<ModuleDbContext>(sp => sp.GetRequiredService<ProjectsDbContext>());
        return services;
    }
}
