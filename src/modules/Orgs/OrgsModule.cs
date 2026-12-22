using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Orgs.Application;
using Orgs.Infrastructure;
using Platform;

namespace Orgs;

public static class OrgsModule
{
    /// <summary>Registers the Orgs DbContext, the module API and the current-user service.</summary>
    /// <param name="services">The DI container to add to.</param>
    /// <param name="connectionString">PostgreSQL connection string.</param>
    public static IServiceCollection AddOrgsModule(this IServiceCollection services, string connectionString)
    {
        services.AddDbContext<OrgsDbContext>(o => o.UseNpgsql(connectionString,
            n => n.MigrationsHistoryTable("__ef_migrations", OrgsDbContext.SchemaName)));
        services.AddScoped<ModuleDbContext>(sp => sp.GetRequiredService<OrgsDbContext>());
        services.AddScoped<IPersonalData, Orgs.Infrastructure.OrgsPersonalData>();
        services.AddScoped<IOrgsApi, OrgsService>();
        services.AddScoped<ISearchSource, PeopleSearch>();
        services.AddScoped<CurrentUser>();
        services.AddScoped<ICurrentUser>(sp => sp.GetRequiredService<CurrentUser>());
        services.AddScoped<ISessionState>(sp => sp.GetRequiredService<CurrentUser>());
        services.AddScoped<IAuditLog, AuditLog>();
        services.AddSingleton<IHourlyJob, AuditRetentionJob>();
        return services;
    }
}
