using Accounts.Application;
using Accounts.Infrastructure;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.DataProtection.KeyManagement;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;

namespace Accounts;

public static class AccountsModule
{
    /// <summary>Registers Identity, the auth cookie, signing keys in the DB and the accounts DbContext.</summary>
    /// <param name="services">The DI container to add to.</param>
    /// <param name="connectionString">PostgreSQL connection string.</param>
    /// <param name="config">App configuration (external sign-in).</param>
    public static IServiceCollection AddAccountsModule(this IServiceCollection services, string connectionString, IConfiguration config)
    {
        services.AddDbContext<AccountsDbContext>(o => o.UseNpgsql(connectionString,
            n => n.MigrationsHistoryTable("__ef_migrations", AccountsDbContext.SchemaName)));

        services.AddDataProtection().SetApplicationName("pm");
        services.AddSingleton<IConfigureOptions<KeyManagementOptions>>(sp =>
            new ConfigureOptions<KeyManagementOptions>(o => o.XmlRepository = new DbKeyRepository(sp.GetRequiredService<IServiceScopeFactory>())));

        var auth = services.AddAuthentication(IdentityConstants.ApplicationScheme);
        auth.AddIdentityCookies();
        ExternalLogins.Add(auth, config);
        services.AddAuthorization();
        services.AddSingleton<SecurityLog>();
        services.AddIdentityCore<AppUser>(o =>
            {
                o.User.RequireUniqueEmail = true;
                o.SignIn.RequireConfirmedEmail = true;
                o.Password.RequiredLength = 12; // canvas: "At least 12 characters"; no composition rules (NIST 800-63B)
                o.Password.RequireDigit = false;
                o.Password.RequireLowercase = false;
                o.Password.RequireUppercase = false;
                o.Password.RequireNonAlphanumeric = false;
                o.Lockout.MaxFailedAccessAttempts = 5;
                o.Lockout.DefaultLockoutTimeSpan = TimeSpan.FromMinutes(15);
                o.Lockout.AllowedForNewUsers = true;
                o.Tokens.PasswordResetTokenProvider = ResetTokenProvider.ProviderName;
            })
            .AddEntityFrameworkStores<AccountsDbContext>()
            .AddUserStore<HashedCodesUserStore>()
            .AddSignInManager()
            .AddClaimsPrincipalFactory<OrgClaimsFactory>()
            .AddDefaultTokenProviders()
            .AddTokenProvider<ResetTokenProvider>(ResetTokenProvider.ProviderName);

        services.ConfigureApplicationCookie(o =>
        {
            o.Cookie.Name = "pm.auth";
            o.Cookie.HttpOnly = true;
            o.Cookie.SameSite = SameSiteMode.Lax;
            o.Cookie.SecurePolicy = CookieSecurePolicy.SameAsRequest; // https everywhere outside localhost
            o.ExpireTimeSpan = TimeSpan.FromDays(14);
            o.SlidingExpiration = true;
            // An API answers 401/403; the SPA decides where to go.
            o.Events.OnRedirectToLogin = ctx => Status(ctx.Response, 401);
            o.Events.OnRedirectToAccessDenied = ctx => Status(ctx.Response, 403);
        });

        // "Remember this device": 30 days from the code, not extended by use.
        services.Configure<Microsoft.AspNetCore.Authentication.Cookies.CookieAuthenticationOptions>(IdentityConstants.TwoFactorRememberMeScheme, o =>
        {
            o.ExpireTimeSpan = TimeSpan.FromDays(30);
            o.SlidingExpiration = false;
        });
        // "Sign out other devices", a new password and an admin reset end other sessions within a minute.
        services.Configure<SecurityStampValidatorOptions>(o => o.ValidationInterval = TimeSpan.FromMinutes(1));

        return services;
    }

    /// <summary>Answers with a bare status code instead of redirecting (the SPA handles navigation).</summary>
    /// <param name="response">The response to set.</param>
    /// <param name="code">HTTP status code.</param>
    private static Task Status(HttpResponse response, int code)
    {
        response.StatusCode = code;
        return Task.CompletedTask;
    }
}
