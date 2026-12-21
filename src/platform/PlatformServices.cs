using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace Platform;

public static class PlatformServices
{
    /// <summary>Key of the real provider (SMTP or the log) that the email queue sends through.</summary>
    public const string EmailTransport = "email-transport";

    /// <summary>
    /// Registers the tenant, outbox dispatcher, clock and email transport (SMTP when <c>Email:Smtp:Host</c> is set, else the log).
    /// <see cref="IEmailSender"/> sends directly until a module (Notifications) replaces it with the queue. Shared by the API and the worker.
    /// </summary>
    /// <param name="services">The DI container to add to.</param>
    public static IServiceCollection AddPlatform(this IServiceCollection services)
    {
        services.AddScoped(sp => new TenantContext(sp.GetService<IHttpContextAccessor>()));
        services.AddScoped<ITenantContext>(sp => sp.GetRequiredService<TenantContext>());
        services.AddSingleton<OutboxDispatcher>();
        services.TryAddSingleton(TimeProvider.System);
        services.TryAddKeyedSingleton<IEmailSender>(EmailTransport, (sp, _) => sp.GetRequiredService<IConfiguration>()["Email:Smtp:Host"] is { Length: > 0 }
            ? ActivatorUtilities.CreateInstance<SmtpEmailSender>(sp)
            : ActivatorUtilities.CreateInstance<LogEmailSender>(sp));
        services.TryAddSingleton(sp => sp.GetRequiredKeyedService<IEmailSender>(EmailTransport));
        return services;
    }
}
