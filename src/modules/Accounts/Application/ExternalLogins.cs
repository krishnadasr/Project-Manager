using System.Security.Claims;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.OAuth;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Platform;

namespace Accounts.Application;

/// <summary>
/// Google and Microsoft sign-in (FR-13.1, FR-1.5). Off unless <c>Auth:External:Enabled</c> is true, and then only for providers that have a
/// client id and secret (<c>Auth:Google:ClientId</c> and so on, Key Vault). While off, nothing is registered or mapped: every address answers 404.
/// </summary>
public static class ExternalLogins
{
    /// <summary>Where all of it lives, the providers' callbacks included, so one proxy rule (/api) covers it.</summary>
    public const string Path = "/api/auth/external";
    /// <summary>Claim: "true" when the provider itself checked the address. Microsoft never says so.</summary>
    public const string VerifiedClaim = "email_verified";
    private static readonly string[] All = ["Google", "Microsoft"];

    /// <summary>The providers that are switched on; empty while the feature is off.</summary>
    /// <param name="config">App configuration.</param>
    public static IReadOnlyList<string> Providers(IConfiguration config) => !config.GetValue<bool>("Auth:External:Enabled")
        ? []
        : [.. All.Where(p => config[$"Auth:{p}:ClientId"] is { Length: > 0 } && config[$"Auth:{p}:ClientSecret"] is { Length: > 0 })];

    /// <summary>Registers the handlers of the providers that are switched on.</summary>
    /// <param name="auth">The authentication builder.</param>
    /// <param name="config">App configuration.</param>
    internal static void Add(AuthenticationBuilder auth, IConfiguration config)
    {
        void Common(OAuthOptions o, string provider)
        {
            o.ClientId = config[$"Auth:{provider}:ClientId"]!;
            o.ClientSecret = config[$"Auth:{provider}:ClientSecret"]!;
            o.CallbackPath = $"{Path}/{provider.ToLowerInvariant()}/callback";
            o.SignInScheme = IdentityConstants.ExternalScheme;
            // Cancelled at the provider, or a stale tab: back to the sign-in page, not an error page.
            o.Events.OnRemoteFailure = ctx =>
            {
                ctx.Response.Redirect("/app/sign-in?external=failed");
                ctx.HandleResponse();
                return Task.CompletedTask;
            };
        }

        foreach (var provider in Providers(config))
        {
            _ = provider == "Google"
                ? auth.AddGoogle(o =>
                {
                    Common(o, provider);
                    o.ClaimActions.MapJsonKey(VerifiedClaim, VerifiedClaim);
                })
                : auth.AddMicrosoftAccount(o => Common(o, provider));
        }
    }

    /// <summary>
    /// The callback address must be the public one the provider knows, not the API's own behind the proxy. Taken from configuration, so a forged Host header changes nothing.
    /// </summary>
    /// <param name="app">The pipeline; before authentication.</param>
    /// <param name="config">App configuration.</param>
    public static void UseExternalLoginAddress(this IApplicationBuilder app, IConfiguration config)
    {
        if (Providers(config).Count == 0)
        {
            return;
        }

        var site = new Uri(AppUrls.Base(config));
        app.Use((ctx, next) =>
        {
            if (ctx.Request.Path.StartsWithSegments(Path))
            {
                (ctx.Request.Scheme, ctx.Request.Host) = (site.Scheme, new(site.Authority));
            }

            return next(ctx);
        });
    }

    /// <summary>What the provider said about the person.</summary>
    /// <param name="info">The external login.</param>
    internal static (string? Email, string Name, bool Verified) Who(ExternalLoginInfo info)
    {
        var email = info.Principal.FindFirstValue(ClaimTypes.Email)?.Trim().ToLowerInvariant();
        return (email, info.Principal.FindFirstValue(ClaimTypes.Name)?.Trim() ?? "", string.Equals(info.Principal.FindFirstValue(VerifiedClaim), "true", StringComparison.OrdinalIgnoreCase));
    }
}
