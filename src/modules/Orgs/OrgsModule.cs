using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Orgs.Application;
using Orgs.Infrastructure;
using Platform;

namespace Orgs;

public static class OrgsModule
{
    public static IServiceCollection AddOrgsModule(this IServiceCollection services, string connectionString)
    {
        services.AddDbContext<OrgsDbContext>(o => o.UseNpgsql(connectionString,
            n => n.MigrationsHistoryTable("__ef_migrations", OrgsDbContext.SchemaName)));
        services.AddScoped<ModuleDbContext>(sp => sp.GetRequiredService<OrgsDbContext>());
        services.AddScoped<IOrgsApi, OrgsService>();
        services.AddScoped<ICurrentUser, CurrentUser>();
        return services;
    }
}
