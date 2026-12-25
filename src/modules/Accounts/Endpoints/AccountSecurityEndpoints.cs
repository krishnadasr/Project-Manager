using System.Text.Encodings.Web;
using Accounts.Infrastructure;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Routing;
using Orgs.Application;
using Platform;

namespace Accounts.Endpoints;

/// <summary>Second step of signing in.</summary>
/// <param name="Code">Six digits from the app, or a recovery code.</param>
/// <param name="Recovery">The code is a recovery code.</param>
/// <param name="RememberDevice">Skip this step on this device for 30 days.</param>
public sealed record TwoFactorSignInRequest(string? Code, bool Recovery = false, bool RememberDevice = false);

/// <summary>A code from the authenticator app.</summary>
/// <param name="Code">Six digits.</param>
public sealed record CodeRequest(string? Code);

/// <summary>The current password, to confirm a security change.</summary>
/// <param name="Password">Current password.</param>
public sealed record PasswordRequest(string? Password);

/// <summary>Change password form.</summary>
/// <param name="Current">Current password.</param>
/// <param name="Password">New password.</param>
public sealed record ChangePasswordRequest(string? Current, string? Password);

/// <summary>Own profile form.</summary>
/// <param name="Name">Full name.</param>
/// <param name="Title">Job title.</param>
/// <param name="Skills">Skills.</param>
/// <param name="WeeklyHours">Weekly capacity.</param>
public sealed record ProfileRequest(string? Name, string? Title, string[]? Skills, decimal WeeklyHours);

/// <summary>FR-1.2 and FR-2.4: two-factor (Identity's authenticator), password, other sessions, own profile.</summary>
public static class AccountSecurityEndpoints
{
    /// <summary>How many recovery codes a user gets.</summary>
    private const int RecoveryCodes = 10;

    /// <summary>Maps /api/auth/two-factor, /api/me/two-factor, /api/me/password, /api/me/sessions, /api/me/profile and the admin reset.</summary>
    /// <param name="app">The route builder.</param>
    public static void MapAccountSecurityEndpoints(this IEndpointRouteBuilder app)
    {
        app.MapPost("/api/auth/two-factor", SecondStep).RequireRateLimiting(AuthEndpoints.RateLimitPolicy);

        var me = app.MapGroup("/api/me").AddEndpointFilter(async (ctx, next) =>
            ctx.HttpContext.User.Identity?.IsAuthenticated == true ? await next(ctx) : Results.Problem(statusCode: 401, title: "Sign in first."));
        me.MapGet("/two-factor", async (HttpContext http, UserManager<AppUser> users) =>
            await users.GetUserAsync(http.User) is { } u ? Results.Ok(new { Enabled = u.TwoFactorEnabled, CodesLeft = await users.CountRecoveryCodesAsync(u) }) : Gone());
        me.MapPost("/two-factor/setup", Setup).RequireRateLimiting(AuthEndpoints.RateLimitPolicy);
        me.MapPost("/two-factor/enable", Enable).RequireRateLimiting(AuthEndpoints.RateLimitPolicy);
        me.MapPost("/two-factor/recovery-codes", NewCodes).RequireRateLimiting(AuthEndpoints.RateLimitPolicy);
        me.MapPost("/two-factor/disable", Disable).RequireRateLimiting(AuthEndpoints.RateLimitPolicy);
        me.MapPost("/password", ChangePassword).RequireRateLimiting(AuthEndpoints.RateLimitPolicy);
        me.MapPost("/sessions/end-others", async (HttpContext http, UserManager<AppUser> users, SignInManager<AppUser> signIn) =>
        {
            if (await users.GetUserAsync(http.User) is not { } user)
            {
                return Gone();
            }

            await users.UpdateSecurityStampAsync(user);
            await signIn.RefreshSignInAsync(user);
            return Results.NoContent();
        });
        me.MapPut("/profile", SaveProfile);

        app.MapPost("/api/org/members/{userId:guid}/two-factor/reset", ResetTwoFactor).RequireOrgPermission(Permissions.OrgAdmin);
    }

    /// <summary>POST /api/auth/two-factor: finishes a sign-in that needs a code. Wrong app codes count towards the account lockout.</summary>
    private static async Task<IResult> SecondStep(TwoFactorSignInRequest req, SignInManager<AppUser> signIn, IOrgsApi orgs, IAuditLog audit, CancellationToken ct)
    {
        if (await signIn.GetTwoFactorAuthenticationUserAsync() is not { } user)
        {
            return Results.Problem(statusCode: 401, type: "start-again", title: "This sign-in has expired. Enter your password again.");
        }

        var code = (req.Code ?? "").Replace(" ", "");
        var result = req.Recovery
            ? await signIn.TwoFactorRecoveryCodeSignInAsync(code)
            : await signIn.TwoFactorAuthenticatorSignInAsync(code.Replace("-", ""), isPersistent: true, req.RememberDevice);
        await AuthEndpoints.AuditAsync(orgs, audit, user, result.Succeeded ? AuditActions.SignIn : AuditActions.TwoFactorFailed,
            result.Succeeded ? req.Recovery ? "with a recovery code" : "with two-factor" : null, ct);
        return result.Succeeded ? Results.NoContent()
            : result.IsLockedOut ? Results.Problem(statusCode: 423, type: "locked-out", title: "Too many wrong codes. Try again in 15 minutes.")
            : Results.ValidationProblem(new Dictionary<string, string[]> { ["code"] = [req.Recovery ? "That recovery code is wrong or already used." : "That code is wrong or has expired."] });
    }

    /// <summary>POST setup: a new key and its otpauth link (the page draws the QR code). Nothing changes until a code is confirmed.</summary>
    private static async Task<IResult> Setup(HttpContext http, UserManager<AppUser> users, IUserStore<AppUser> store, CancellationToken ct)
    {
        if (await users.GetUserAsync(http.User) is not { } user)
        {
            return Gone();
        }

        if (user.TwoFactorEnabled)
        {
            return Results.Problem(statusCode: 409, title: "Two-factor is already on.");
        }

        // Straight to the store: ResetAuthenticatorKeyAsync also changes the security stamp, which signed out every other device just for looking at this page.
        var key = users.GenerateNewAuthenticatorKey();
        await ((IUserAuthenticatorKeyStore<AppUser>)store).SetAuthenticatorKeyAsync(user, key, ct);
        await users.UpdateAsync(user);
        var (issuer, account) = (UrlEncoder.Default.Encode(Brand.Name), UrlEncoder.Default.Encode(user.Email!));
        return Results.Ok(new { Key = key, Uri = $"otpauth://totp/{issuer}:{account}?secret={key}&issuer={issuer}&digits=6" });
    }

    /// <summary>POST enable: the first right code turns two-factor on and returns the recovery codes, once.</summary>
    private static async Task<IResult> Enable(CodeRequest req, HttpContext http, UserManager<AppUser> users, SignInManager<AppUser> signIn, IAuditLog audit, CancellationToken ct)
    {
        if (await users.GetUserAsync(http.User) is not { } user)
        {
            return Gone();
        }

        if (user.TwoFactorEnabled)
        {
            return Results.Problem(statusCode: 409, title: "Two-factor is already on.");
        }

        if (!await users.VerifyTwoFactorTokenAsync(user, users.Options.Tokens.AuthenticatorTokenProvider, (req.Code ?? "").Replace(" ", "").Replace("-", "")))
        {
            return Results.ValidationProblem(new Dictionary<string, string[]> { ["code"] = ["That code is wrong. Check the time on your phone and try the next code."] });
        }

        await users.SetTwoFactorEnabledAsync(user, true);
        var codes = await users.GenerateNewTwoFactorRecoveryCodesAsync(user, RecoveryCodes);
        await signIn.RefreshSignInAsync(user);
        await WriteAsync(audit, http, AuditActions.TwoFactorOn, ct);
        return Results.Ok(new { RecoveryCodes = codes });
    }

    /// <summary>POST recovery-codes: ten new codes; the old ones stop working.</summary>
    private static async Task<IResult> NewCodes(PasswordRequest req, HttpContext http, UserManager<AppUser> users, SignInManager<AppUser> signIn)
    {
        var (user, error) = await ConfirmAsync(req.Password, http, users, signIn);
        return error ?? (user!.TwoFactorEnabled
            ? Results.Ok(new { RecoveryCodes = await users.GenerateNewTwoFactorRecoveryCodesAsync(user, RecoveryCodes) })
            : Results.Problem(statusCode: 409, title: "Turn on two-factor first."));
    }

    /// <summary>POST disable: needs the password; refused while the organization requires two-factor.</summary>
    private static async Task<IResult> Disable(PasswordRequest req, HttpContext http, UserManager<AppUser> users, SignInManager<AppUser> signIn, ISessionState session, IAuditLog audit, CancellationToken ct)
    {
        if ((await session.GetSessionAsync(ct))?.TwoFactorDeadline is not null)
        {
            return Results.Problem(statusCode: 409, title: "Your organization requires two-factor, so it can't be turned off.");
        }

        var (user, error) = await ConfirmAsync(req.Password, http, users, signIn);
        if (error is not null)
        {
            return error;
        }

        await TurnOffAsync(user!, users);
        await signIn.RefreshSignInAsync(user!);
        await WriteAsync(audit, http, AuditActions.TwoFactorOff, ct);
        return Results.NoContent();
    }

    /// <summary>POST /api/org/members/{userId}/two-factor/reset: for someone who lost their phone and codes. Only an Owner may do it to an Owner. Audited, and their sessions end.</summary>
    private static async Task<IResult> ResetTwoFactor(Guid userId, IOrgsApi orgs, ICurrentUser me, UserManager<AppUser> users, IEmailSender email, IAuditLog audit, CancellationToken ct)
    {
        if (await orgs.GetMemberAsync(userId, ct) is not { } member || await users.FindByIdAsync(userId.ToString()) is not { } user)
        {
            return PermissionFilters.NotFound();
        }

        if (member.Role == OrgRole.Owner && await me.GetOrgRoleAsync(ct) != OrgRole.Owner)
        {
            return PermissionFilters.Forbidden();
        }

        if (!user.TwoFactorEnabled)
        {
            return Results.Problem(statusCode: 409, title: "This person doesn't use two-factor.");
        }

        await TurnOffAsync(user, users);
        await audit.WriteAsync(AuditActions.TwoFactorReset, targetUserId: userId, ct: ct);
        await email.SendAsync(user.Email!, $"Your {Brand.Name} two-factor was reset",
            $"Hi {user.DisplayName},\n\n{me.Name} reset two-factor sign-in for your account. You can now sign in with your password only. Set it up again in Profile, Security.\n\nIf you didn't ask for this, tell your admin now.", EmailPriority.Critical, ct);
        return Results.NoContent();
    }

    /// <summary>POST /api/me/password: changes the password and ends the user's other sessions.</summary>
    private static async Task<IResult> ChangePassword(ChangePasswordRequest req, HttpContext http, UserManager<AppUser> users, SignInManager<AppUser> signIn, IAuditLog audit, CancellationToken ct)
    {
        var (user, error) = await ConfirmAsync(req.Current, http, users, signIn);
        if (error is not null)
        {
            return error;
        }

        var result = await users.ChangePasswordAsync(user!, req.Current!, req.Password ?? "");
        if (!result.Succeeded)
        {
            return Results.ValidationProblem(new Dictionary<string, string[]> { ["newPassword"] = result.Errors.Select(e => e.Description).ToArray() });
        }

        await signIn.RefreshSignInAsync(user!);
        await WriteAsync(audit, http, AuditActions.PasswordChanged, ct);
        return Results.NoContent();
    }

    /// <summary>PUT /api/me/profile: name, title, skills and weekly capacity of the caller.</summary>
    private static async Task<IResult> SaveProfile(ProfileRequest req, HttpContext http, UserManager<AppUser> users, SignInManager<AppUser> signIn, IOrgsApi orgs, ICurrentUser me, CancellationToken ct)
    {
        if (await users.GetUserAsync(http.User) is not { } user || await me.GetOrgRoleAsync(ct) is null)
        {
            return Gone();
        }

        var errors = new Dictionary<string, string[]>();
        var name = req.Name?.Trim() ?? "";
        var skills = (req.Skills ?? []).Select(s => s.Trim()).Where(s => s.Length > 0).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
        if (name.Length is 0 or > 100)
        {
            errors["name"] = ["Enter your name."];
        }

        if (req.Title?.Length > 100)
        {
            errors["title"] = ["Keep the title under 100 characters."];
        }

        if (skills.Count > 30 || skills.Any(s => s.Length > 40))
        {
            errors["skills"] = ["Up to 30 skills of 40 characters."];
        }

        if (req.WeeklyHours is < 0 or > 80)
        {
            errors["weeklyHours"] = ["Enter 0 to 80 hours."];
        }

        if (errors.Count > 0)
        {
            return Results.ValidationProblem(errors);
        }

        await orgs.UpdateProfileAsync(user.Id, name, string.IsNullOrWhiteSpace(req.Title) ? null : req.Title.Trim(), skills, req.WeeklyHours, ct);
        if (user.DisplayName != name)
        {
            user.DisplayName = name;
            await users.UpdateAsync(user);
            await signIn.RefreshSignInAsync(user); // the name is a cookie claim
        }

        return Results.NoContent();
    }

    /// <summary>Checks the current password; wrong ones count towards the lockout.</summary>
    private static async Task<(AppUser? User, IResult? Error)> ConfirmAsync(string? password, HttpContext http, UserManager<AppUser> users, SignInManager<AppUser> signIn)
    {
        if (await users.GetUserAsync(http.User) is not { } user)
        {
            return (null, Gone());
        }

        var result = await signIn.CheckPasswordSignInAsync(user, password ?? "", lockoutOnFailure: true);
        return result.Succeeded ? (user, null)
            : (null, result.IsLockedOut ? Results.Problem(statusCode: 423, type: "locked-out", title: "Too many failed attempts. Try again in 15 minutes.")
                : Results.ValidationProblem(new Dictionary<string, string[]> { ["password"] = ["That password is wrong."] }));
    }

    /// <summary>Turns two-factor off and forgets the key and codes. The new security stamp ends other sessions and remembered devices.</summary>
    private static async Task TurnOffAsync(AppUser user, UserManager<AppUser> users)
    {
        await users.SetTwoFactorEnabledAsync(user, false);
        await users.ResetAuthenticatorKeyAsync(user);
        await users.GenerateNewTwoFactorRecoveryCodesAsync(user, 0);
    }

    /// <summary>Audits an account change in the current org (skipped for an account without one).</summary>
    private static Task WriteAsync(IAuditLog audit, HttpContext http, string action, CancellationToken ct) =>
        http.User.FindFirst(TenantContext.OrgClaim) is null ? Task.CompletedTask : audit.WriteAsync(action, ct: ct);

    private static IResult Gone() => Results.Problem(statusCode: 401, title: "Sign in first.");
}
