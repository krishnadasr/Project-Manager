using System.Security.Cryptography;
using System.Text;
using Accounts.Infrastructure;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Identity.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Orgs.Application;
using Platform;

namespace Accounts.Application;

/// <summary>Identity's EF store, except that recovery codes are stored as hashes (Identity keeps them readable).</summary>
internal sealed class HashedCodesUserStore(AccountsDbContext db, IdentityErrorDescriber? describer = null)
    : UserStore<AppUser, IdentityRole<Guid>, AccountsDbContext, Guid>(db, describer)
{
    /// <summary>Stores the hashes of new codes.</summary>
    /// <param name="user">The user.</param>
    /// <param name="recoveryCodes">The codes as shown once to the user.</param>
    /// <param name="cancellationToken">Cancels the write.</param>
    public override Task ReplaceCodesAsync(AppUser user, IEnumerable<string> recoveryCodes, CancellationToken cancellationToken) =>
        base.ReplaceCodesAsync(user, recoveryCodes.Select(c => Hash(user, c)), cancellationToken);

    /// <summary>Uses up one code.</summary>
    /// <param name="user">The user.</param>
    /// <param name="code">The code as typed.</param>
    /// <param name="cancellationToken">Cancels the write.</param>
    public override async Task<bool> RedeemCodeAsync(AppUser user, string code, CancellationToken cancellationToken)
    {
        // Not the base: it writes the remaining codes back through ReplaceCodesAsync, which would hash them again.
        var stored = (await GetTokenAsync(user, Provider, TokenName, cancellationToken) ?? "").Split(';', StringSplitOptions.RemoveEmptyEntries);
        var hash = Hash(user, code);
        if (!stored.Contains(hash))
        {
            return false;
        }

        await SetTokenAsync(user, Provider, TokenName, string.Join(';', stored.Where(s => s != hash)), cancellationToken);
        return true;
    }

    // The names Identity's own store uses, so its CountCodesAsync keeps working.
    private const string Provider = "[AspNetUserStore]";
    private const string TokenName = "RecoveryCodes";

    /// <summary>SHA-256 is enough here: the codes are random, not chosen by people.</summary>
    private static string Hash(AppUser user, string code) =>
        Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes($"{user.Id}:{code.Trim().ToUpperInvariant()}")));
}

/// <summary>Ends sessions of deactivated members at once, and blocks everything but the two-factor setup once the org's deadline has passed.</summary>
public static class SessionGate
{
    /// <summary>Adds the gate. Goes right after authentication.</summary>
    /// <param name="app">The app.</param>
    public static IApplicationBuilder UseSessionGate(this IApplicationBuilder app) => app.Use(async (ctx, next) =>
    {
        var path = ctx.Request.Path;
        // Signing in and out must work with an old cookie; the public pages don't use it.
        var open = path.StartsWithSegments("/api/public") || path.StartsWithSegments("/api/invites") || path.StartsWithSegments("/api/health")
            || (path.StartsWithSegments("/api/auth") && !path.StartsWithSegments("/api/auth/me"));
        if (open || !path.StartsWithSegments("/api") || ctx.User.Identity?.IsAuthenticated != true
            || await ctx.RequestServices.GetRequiredService<ISessionState>().GetSessionAsync(ctx.RequestAborted) is not { } session)
        {
            await next(ctx);
            return;
        }

        if (session.Deactivated)
        {
            await ctx.RequestServices.GetRequiredService<SignInManager<AppUser>>().SignOutAsync();
            await Results.Problem(statusCode: 401, type: "deactivated", title: "Your account was deactivated. Ask an admin of your organization.").ExecuteAsync(ctx);
            return;
        }

        if (session.TwoFactorDeadline <= ctx.RequestServices.GetRequiredService<TimeProvider>().GetUtcNow()
            && !path.StartsWithSegments("/api/auth/me") && !path.StartsWithSegments("/api/me/two-factor")
            && await ctx.RequestServices.GetRequiredService<UserManager<AppUser>>().GetUserAsync(ctx.User) is { TwoFactorEnabled: false })
        {
            await Results.Problem(statusCode: 403, type: "two-factor-required", title: "Your organization requires two-factor sign-in. Set it up to continue.").ExecuteAsync(ctx);
            return;
        }

        await next(ctx);
    });
}
