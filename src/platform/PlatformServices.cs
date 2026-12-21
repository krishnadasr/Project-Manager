using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace Platform;

public static class PlatformServices
{
    /// <summary>Registers the tenant, outbox dispatcher and email sender (SMTP when <c>Email:Smtp:Host</c> is set, else the log). Shared by the API and the worker.</summary>
    /// <param name="services">The DI container to add to.</param>
    public static IServiceCollection AddPlatform(this IServiceCollection services)
    {
        services.AddScoped(sp => new TenantContext(sp.GetService<IHttpContextAccessor>()));
        services.AddScoped<ITenantContext>(sp => sp.GetRequiredService<TenantContext>());
        services.AddSingleton<OutboxDispatcher>();
        services.TryAddSingleton(TimeProvider.System);
        services.TryAddSingleton<IEmailSender>(sp => sp.GetRequiredService<IConfiguration>()["Email:Smtp:Host"] is { Length: > 0 }
            ? ActivatorUtilities.CreateInstance<SmtpEmailSender>(sp)
            : ActivatorUtilities.CreateInstance<LogEmailSender>(sp));
        return services;
    }
}
