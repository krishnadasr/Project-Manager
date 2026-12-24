using Accounts.Application;
using Accounts.Infrastructure;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.Configuration;
using Orgs.Application;
using Platform;

namespace Accounts.Endpoints;

/// <summary>Rest of the sign-up form after Google or Microsoft: the address comes from the provider, never from here.</summary>
/// <param name="Name">Full name.</param>
/// <param name="OrgName">Workspace name.</param>
/// <param name="AcceptTerms">Terms accepted.</param>
/// <param name="InviteCode">Beta code.</param>
public sealed record ExternalSignUpRequest(string Name, string OrgName, bool AcceptTerms, string? InviteCode = null);

/// <summary>Sign-in with Google or Microsoft (FR-13.1, FR-1.5). Mapped only while switched on (<see cref="ExternalLogins"/>).</summary>
public static class ExternalAuthEndpoints
{
    /// <summary>Maps /api/public/sign-in-options always, /api/auth/external and /api/me/external-logins only while switched on.</summary>
    /// <param name="app">The route builder.</param>
    /// <param name="config">App configuration.</param>
    public static void MapExternalAuthEndpoints(this IEndpointRouteBuilder app, IConfiguration config)
    {
        var providers = ExternalLogins.Providers(config);
        app.MapGet("/api/public/sign-in-options", () => Results.Ok(new { providers }));
        if (providers.Count == 0)
        {
            return;
        }

        var ext = app.MapGroup(ExternalLogins.Path).RequireRateLimiting(AuthEndpoints.RateLimitPolicy);
        ext.MapGet("/{provider}/start", (string provider, string? returnUrl, SignInManager<AppUser> signIn) =>
            providers.FirstOrDefault(p => p.Equals(provider, StringComparison.OrdinalIgnoreCase)) is not { } scheme
                ? Results.Problem(statusCode: 404, title: "Not found.")
                : Results.Challenge(signIn.ConfigureExternalAuthenticationProperties(scheme, $"{ExternalLogins.Path}/done?returnUrl={Uri.EscapeDataString(Local(returnUrl))}"), [scheme]));
        ext.MapGet("/done", Done);
        ext.MapGet("/pending", async (SignInManager<AppUser> signIn) =>
            await signIn.GetExternalLoginInfoAsync() is { } info && ExternalLogins.Who(info) is { Email: not null } who
                ? Results.Ok(new { provider = info.LoginProvider, who.Email, who.Name })
                : Results.Problem(statusCode: 404, title: "Start again from the sign-in page."));
        ext.MapPost("/signup", SignUp);
        ext.MapPost("/link", Link);

        app.MapGet("/api/me/external-logins", async (HttpContext http, UserManager<AppUser> users) =>
            await users.GetUserAsync(http.User) is not { } user ? Results.Problem(statusCode: 401, title: "Sign in first.")
                : Results.Ok((await users.GetLoginsAsync(user)).Select(l => l.LoginProvider)));
        app.MapDelete("/api/me/external-logins/{provider}", Unlink).RequireRateLimiting(AuthEndpoints.RateLimitPolicy);
    }

    /// <summary>Back from the provider. A known login signs in (its second step included); anything else goes to a page and stays signed out.</summary>
    private static async Task<IResult> Done(string? returnUrl, SignInManager<AppUser> signIn, UserManager<AppUser> users, IOrgsApi orgs, IAuditLog audit, CancellationToken ct)
    {
        var back = Uri.EscapeDataString(Local(returnUrl));
        IResult Page(string state) => Results.Redirect($"/app/sign-in?external={state}&returnUrl={back}");
        if (await signIn.GetExternalLoginInfoAsync() is not { } info)
        {
            return Page("failed");
        }

        if (await users.FindByLoginAsync(info.LoginProvider, info.ProviderKey) is { } known)
        {
            if (await orgs.IsDeactivatedAsync(known.Id, ct))
            {
                await signIn.Context.SignOutAsync(IdentityConstants.ExternalScheme);
                return Page("deactivated");
            }

            var result = await signIn.ExternalLoginSignInAsync(info.LoginProvider, info.ProviderKey, isPersistent: true, bypassTwoFactor: false);
            if (result.Succeeded)
            {
                await AuthEndpoints.AuditAsync(orgs, audit, known, AuditActions.SignIn, info.LoginProvider, ct);
                return Results.Redirect(Local(returnUrl));
            }

            return Page(result.RequiresTwoFactor ? "code" : result.IsNotAllowed ? "unverified" : "failed");
        }

        if (ExternalLogins.Who(info).Email is not { } email || !AuthEndpoints.IsEmail(email))
        {
            await signIn.Context.SignOutAsync(IdentityConstants.ExternalScheme);
            return Page("no-email");
        }

        // Same address, but nobody proved yet that it is the same person: the password decides, once.
        return await users.FindByEmailAsync(email) is not null ? Page("link") : Results.Redirect("/app/sign-up?external=1");
    }

    /// <summary>POST signup: account and org as in the normal sign-up, without a password.</summary>
    private static async Task<IResult> SignUp(ExternalSignUpRequest req, SignInManager<AppUser> signIn, UserManager<AppUser> users, IOrgsApi orgs, IEmailSender email, IConfiguration config, CancellationToken ct)
    {
        if (await signIn.GetExternalLoginInfoAsync() is not { } info || ExternalLogins.Who(info) is not { Email: { } address } who || !AuthEndpoints.IsEmail(address))
        {
            return Results.Problem(statusCode: 400, type: "start-again", title: "That took too long. Start again from the sign-in page.");
        }

        var errors = AuthEndpoints.SignUpErrors(req.Name, req.OrgName, req.InviteCode, req.AcceptTerms, config);
        if (errors.Count > 0)
        {
            return Results.ValidationProblem(errors);
        }

        if (await users.FindByEmailAsync(address) is not null)
        {
            return Results.Problem(statusCode: 409, type: "email-taken", title: "This email is already registered. Sign in instead?");
        }

        var user = AuthEndpoints.NewUser(address, req.Name);
        user.EmailConfirmed = who.Verified;
        var created = await users.CreateAsync(user);
        if (!created.Succeeded)
        {
            return AuthEndpoints.IdentityProblem(created, "email");
        }

        await AuthEndpoints.CreateOrgAsync(user, req.OrgName, users, orgs, ct, () => users.AddLoginAsync(user, info));
        await signIn.Context.SignOutAsync(IdentityConstants.ExternalScheme);
        if (!who.Verified)
        {
            await AuthEndpoints.SendVerificationAsync(user, users, email, config, ct);
            return Results.Accepted(value: new { email = address, verify = true });
        }

        await signIn.SignInAsync(user, isPersistent: true, info.LoginProvider);
        return Results.Ok(new { email = address, verify = false });
    }

    /// <summary>POST link: right after a password sign-in, for the account with the same address only.</summary>
    private static async Task<IResult> Link(HttpContext http, SignInManager<AppUser> signIn, UserManager<AppUser> users, IOrgsApi orgs, IAuditLog audit, CancellationToken ct)
    {
        if (await users.GetUserAsync(http.User) is not { } user)
        {
            return Results.Problem(statusCode: 401, title: "Sign in first.");
        }

        if (await signIn.GetExternalLoginInfoAsync() is not { } info || !string.Equals(ExternalLogins.Who(info).Email, user.Email, StringComparison.OrdinalIgnoreCase))
        {
            return Results.Problem(statusCode: 400, type: "start-again", title: "Couldn't connect it: the addresses differ or it took too long. Start again from the sign-in page.");
        }

        await http.SignOutAsync(IdentityConstants.ExternalScheme);
        if (!(await users.AddLoginAsync(user, info)).Succeeded)
        {
            return Results.Problem(statusCode: 409, title: $"This {info.LoginProvider} account is already connected.");
        }

        await AuthEndpoints.AuditAsync(orgs, audit, user, AuditActions.LoginConnected, info.LoginProvider, ct);
        return Results.NoContent();
    }

    /// <summary>DELETE one connected login. The last way in can't be removed.</summary>
    private static async Task<IResult> Unlink(string provider, HttpContext http, UserManager<AppUser> users, SignInManager<AppUser> signIn, IOrgsApi orgs, IAuditLog audit, CancellationToken ct)
    {
        if (await users.GetUserAsync(http.User) is not { } user)
        {
            return Results.Problem(statusCode: 401, title: "Sign in first.");
        }

        var logins = await users.GetLoginsAsync(user);
        if (logins.FirstOrDefault(l => l.LoginProvider.Equals(provider, StringComparison.OrdinalIgnoreCase)) is not { } login)
        {
            return PermissionFilters.NotFound();
        }

        if (logins.Count == 1 && !await users.HasPasswordAsync(user))
        {
            return Results.Problem(statusCode: 409, title: "Set a password first (Forgot password on the sign-in page), or you could not sign in again.");
        }

        await users.RemoveLoginAsync(user, login.LoginProvider, login.ProviderKey);
        await signIn.RefreshSignInAsync(user); // the security stamp changed: keeps this session, ends the others
        await AuthEndpoints.AuditAsync(orgs, audit, user, AuditActions.LoginDisconnected, login.LoginProvider, ct);
        return Results.NoContent();
    }

    /// <summary>Only pages of the app: never another site.</summary>
    private static string Local(string? url) => url is not null && (url == "/app" || url.StartsWith("/app/", StringComparison.Ordinal)) && !url.Contains('\\') && !url.Any(char.IsControl) ? url : "/app";
}
