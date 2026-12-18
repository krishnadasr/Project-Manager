using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace Platform;

public static class PlatformServices
{
    /// <summary>Registers the tenant, outbox dispatcher and dev email sender. Shared by the API and the worker.</summary>
    /// <param name="services">The DI container to add to.</param>
    public static IServiceCollection AddPlatform(this IServiceCollection services)
    {
        services.AddScoped(sp => new TenantContext(sp.GetService<IHttpContextAccessor>()));
        services.AddScoped<ITenantContext>(sp => sp.GetRequiredService<TenantContext>());
        services.AddSingleton<OutboxDispatcher>();
        services.TryAddSingleton<IEmailSender, LogEmailSender>();
        return services;
    }
}
