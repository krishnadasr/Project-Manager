using System.ComponentModel.DataAnnotations;
using Accounts.Application;
using Accounts.Infrastructure;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.Configuration;
using Orgs.Application;
using Platform;

namespace Accounts.Endpoints;

/// <summary>Sign-up form.</summary>
/// <param name="Name">Display name.</param>
/// <param name="Email">Email address.</param>
/// <param name="Password">Password.</param>
/// <param name="OrgName">Name of the new workspace.</param>
/// <param name="AcceptTerms">Ticked the terms box.</param>
/// <param name="InviteCode">Private beta code.</param>
public sealed record SignUpRequest(string Name, string Email, string Password, string OrgName, bool AcceptTerms, string? InviteCode = null);
/// <summary>Sign-in form.</summary>
/// <param name="Email">Email address.</param>
/// <param name="Password">Password.</param>
/// <param name="Remember">Keep the cookie after the browser closes.</param>
public sealed record SignInRequest(string Email, string Password, bool Remember = true);
/// <summary>A request that carries only an email.</summary>
/// <param name="Email">Email address.</param>
public sealed record EmailRequest(string Email);
/// <summary>Values from the verify-email link.</summary>
/// <param name="UserId">The user's id.</param>
/// <param name="Token">Token from the email link.</param>
public sealed record VerifyRequest(Guid UserId, string Token);
/// <summary>Reset-password form.</summary>
/// <param name="Email">Email address.</param>
/// <param name="Token">Token from the email link.</param>
/// <param name="Password">The new password.</param>
public sealed record ResetRequest(string Email, string Token, string Password);
/// <summary>Accept-invite form.</summary>
/// <param name="Name">Display name (new accounts only).</param>
/// <param name="Password">Password.</param>
/// <param name="AcceptTerms">Ticked the terms box (needed when the invite creates a new account).</param>
public sealed record AcceptInviteRequest(string? Name, string Password, bool AcceptTerms = false);

public static class AuthEndpoints
{
    /// <summary>Rate-limit policy name used by the auth endpoints.</summary>
    public const string RateLimitPolicy = "auth";

    /// <summary>Maps /api/auth/* (sign-up, verify, sign-in/out, reset, me) and the invite endpoints.</summary>
    /// <param name="app">The route builder.</param>
    public static void MapAuthEndpoints(this IEndpointRouteBuilder app)
    {
        var auth = app.MapGroup("/api/auth");
        auth.MapPost("/signup", SignUp).RequireRateLimiting(RateLimitPolicy);
        auth.MapPost("/verify-email", Verify).RequireRateLimiting(RateLimitPolicy);
        auth.MapPost("/resend-verification", Resend).RequireRateLimiting(RateLimitPolicy);
        auth.MapPost("/signin", SignIn).RequireRateLimiting(RateLimitPolicy);
        auth.MapPost("/signout", async (SignInManager<AppUser> signIn) =>
        {
            await signIn.SignOutAsync();
            return Results.NoContent();
        });
        auth.MapPost("/forgot-password", Forgot).RequireRateLimiting(RateLimitPolicy);
        auth.MapPost("/reset-password", Reset).RequireRateLimiting(RateLimitPolicy);
        auth.MapGet("/me", Me);

        app.MapGet("/api/invites/{token}", GetInvite).RequireRateLimiting(RateLimitPolicy);
        app.MapPost("/api/invites/{token}/accept", AcceptInvite).RequireRateLimiting(RateLimitPolicy);
    }

    /// <summary>Private beta: new workspaces need one of the codes in <c>Beta:SignupCodes</c> (comma-separated, Key Vault). Unset = open sign-up (local dev). Joining by org invite never needs a code.</summary>
    /// <param name="config">App configuration.</param>
    /// <param name="code">The code the person typed (case and spaces ignored).</param>
    internal static bool BetaCodeOk(IConfiguration config, string? code)
    {
        var codes = (config["Beta:SignupCodes"] ?? "").Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        return codes.Length == 0 || codes.Contains(code?.Trim(), StringComparer.OrdinalIgnoreCase);
    }

    /// <summary>What is wrong with the parts every kind of sign-up shares, by field.</summary>
    internal static Dictionary<string, string[]> SignUpErrors(string? name, string? orgName, string? inviteCode, bool acceptTerms, IConfiguration config)
    {
        var errors = new Dictionary<string, string[]>();
        if (string.IsNullOrWhiteSpace(name) || name.Length > 100)
        {
            errors["name"] = ["Enter your name."];
        }

        if (string.IsNullOrWhiteSpace(orgName) || orgName.Length > 100)
        {
            errors["orgName"] = ["Name your organization."];
        }

        if (!BetaCodeOk(config, inviteCode))
        {
            errors["inviteCode"] = ["Enter the beta invite code you were sent."];
        }

        if (!acceptTerms)
        {
            errors["acceptTerms"] = ["Please accept the Terms and Privacy Policy."];
        }

        return errors;
    }

    /// <summary>A new account that accepted the current terms; not stored yet.</summary>
    internal static AppUser NewUser(string address, string name) => new()
    {
        Id = Guid.CreateVersion7(), UserName = address, Email = address, DisplayName = name.Trim(),
        TermsVersion = Legal.TermsVersion, TermsAcceptedAt = DateTimeOffset.UtcNow,
    };

    /// <summary>Creates the org of a just-stored account, or removes the account again.</summary>
    /// <param name="first">Something else the account can't be without.</param>
    internal static async Task CreateOrgAsync(AppUser user, string orgName, UserManager<AppUser> users, IOrgsApi orgs, CancellationToken ct, Func<Task<IdentityResult>>? first = null)
    {
        try
        {
            if (first is not null && !(await first()).Succeeded)
            {
                throw new InvalidOperationException("The account could not be completed.");
            }

            user.LastOrgId = await orgs.CreateOrgWithOwnerAsync(user.Id, user.DisplayName, user.Email!, orgName, ct);
            await users.UpdateAsync(user);
        }
        catch
        {
            await users.DeleteAsync(user); // compensate: no account without its org
            throw;
        }
    }

    /// <summary>POST /api/auth/signup: creates the account and its Free org, then emails a verify link.</summary>
    /// <param name="req">Name, email, password, org name, terms, beta code.</param>
    /// <param name="users">Identity user store.</param>
    /// <param name="orgs">Orgs module API.</param>
    /// <param name="email">Email sender.</param>
    /// <param name="config">App configuration (base URL, beta codes).</param>
    /// <param name="ct">Cancels the request.</param>
    private static async Task<IResult> SignUp(SignUpRequest req, UserManager<AppUser> users, IOrgsApi orgs, IEmailSender email, IConfiguration config, CancellationToken ct)
    {
        var errors = SignUpErrors(req.Name, req.OrgName, req.InviteCode, req.AcceptTerms, config);
        if (!IsEmail(req.Email))
        {
            errors["email"] = ["Enter a valid email address."];
        }

        if (errors.Count > 0)
        {
            return Results.ValidationProblem(errors);
        }

        var address = req.Email.Trim().ToLowerInvariant();
        if (await users.FindByEmailAsync(address) is not null)
        {
            return Results.Problem(statusCode: 409, type: "email-taken", title: "This email is already registered. Sign in instead?");
        }

        var user = NewUser(address, req.Name);
        var created = await users.CreateAsync(user, req.Password);
        if (!created.Succeeded)
        {
            return IdentityProblem(created, "password");
        }

        await CreateOrgAsync(user, req.OrgName, users, orgs, ct);

        await SendVerificationAsync(user, users, email, config, ct);
        return Results.Accepted(value: new { email = address });
    }

    /// <summary>POST /api/auth/verify-email: confirms the email and signs the user in.</summary>
    /// <param name="req">User id and token from the email link.</param>
    /// <param name="users">Identity user store.</param>
    /// <param name="signIn">Identity sign-in manager (sets the cookie).</param>
    private static async Task<IResult> Verify(VerifyRequest req, UserManager<AppUser> users, SignInManager<AppUser> signIn)
    {
        var user = await users.FindByIdAsync(req.UserId.ToString());
        if (user is null || !(await users.ConfirmEmailAsync(user, req.Token)).Succeeded)
        {
            return Results.Problem(statusCode: 400, title: "This link is invalid or has expired. Ask for a new one.");
        }

        // With two-factor on, a link from an email is not enough to sign in.
        if (!user.TwoFactorEnabled)
        {
            await signIn.SignInAsync(user, isPersistent: true);
        }

        return Results.NoContent();
    }

    /// <summary>POST /api/auth/resend-verification: sends a new verify link (same 202 answer either way, so emails can't be probed).</summary>
    /// <param name="req">The email address.</param>
    /// <param name="users">Identity user store.</param>
    /// <param name="email">Email sender.</param>
    /// <param name="config">App configuration (base URL, beta codes).</param>
    /// <param name="ct">Cancels the request.</param>
    private static async Task<IResult> Resend(EmailRequest req, UserManager<AppUser> users, IEmailSender email, IConfiguration config, CancellationToken ct)
    {
        if (IsEmail(req.Email) && await users.FindByEmailAsync(req.Email.Trim()) is { EmailConfirmed: false } user)
        {
            await SendVerificationAsync(user, users, email, config, ct);
        }

        return Results.Accepted(); // same answer either way: no account probing
    }

    /// <summary>POST /api/auth/signin: checks the password (with lockout) and sets the cookie.</summary>
    /// <param name="req">Email, password, remember me.</param>
    /// <param name="users">Identity user store.</param>
    /// <param name="signIn">Identity sign-in manager (sets the cookie).</param>
    /// <param name="orgs">Orgs module API.</param>
    /// <param name="audit">Audit log.</param>
    /// <param name="security">Platform security log (emails without an account).</param>
    /// <param name="email">Email sender (burst alert).</param>
    /// <param name="http">The request (client address).</param>
    /// <param name="ct">Cancels the request.</param>
    private static async Task<IResult> SignIn(SignInRequest req, UserManager<AppUser> users, SignInManager<AppUser> signIn, IOrgsApi orgs, IAuditLog audit,
        SecurityLog security, IEmailSender email, HttpContext http, CancellationToken ct)
    {
        var user = IsEmail(req.Email) ? await users.FindByEmailAsync(req.Email.Trim()) : null;
        if (user is null)
        {
            await security.UnknownSignInAsync(req.Email, http.Connection.RemoteIpAddress, email, ct);
            return WrongCredentials();
        }

        var result = await signIn.PasswordSignInAsync(user, req.Password, req.Remember, lockoutOnFailure: true);
        if ((result.Succeeded || result.RequiresTwoFactor) && await orgs.IsDeactivatedAsync(user.Id, ct))
        {
            await signIn.SignOutAsync();
            return Results.Problem(statusCode: 403, type: "deactivated", title: "Your account was deactivated. Ask an admin of your organization.");
        }

        if (result.RequiresTwoFactor)
        {
            return Results.Ok(new { twoFactor = true }); // no session yet: only the short-lived second-step cookie
        }

        await AuditAsync(orgs, audit, user, result.Succeeded ? AuditActions.SignIn : AuditActions.SignInFailed, result.IsLockedOut ? "Locked out" : null, ct);
        if (result.Succeeded)
        {
            return Results.NoContent();
        }

        if (result.IsLockedOut)
        {
            return Results.Problem(statusCode: 423, type: "locked-out", title: "Too many failed attempts. Try again in 15 minutes or reset your password.");
        }

        return result.IsNotAllowed
            ? Results.Problem(statusCode: 403, type: "email-not-verified", title: "Verify your email first. We can send the link again.")
            : WrongCredentials();
    }

    /// <summary>Records a sign-in event in the user's org (there is no session yet, so the org comes from their memberships).</summary>
    /// <param name="orgs">Orgs module API.</param>
    /// <param name="audit">Audit log.</param>
    /// <param name="user">The user.</param>
    /// <param name="action">What happened.</param>
    /// <param name="detail">More.</param>
    /// <param name="ct">Cancels the write.</param>
    internal static async Task AuditAsync(IOrgsApi orgs, IAuditLog audit, AppUser user, string action, string? detail, CancellationToken ct)
    {
        if (await orgs.GetDefaultOrgIdAsync(user.Id, user.LastOrgId, ct) is { } orgId)
        {
            await audit.WriteAsAsync(orgId, user.Id, action, detail, ct);
        }
    }

    /// <summary>POST /api/auth/forgot-password: emails a reset link if the account exists (always 202).</summary>
    /// <param name="req">The email address.</param>
    /// <param name="users">Identity user store.</param>
    /// <param name="email">Email sender.</param>
    /// <param name="config">App configuration (base URL, beta codes).</param>
    /// <param name="ct">Cancels the request.</param>
    private static async Task<IResult> Forgot(EmailRequest req, UserManager<AppUser> users, IEmailSender email, IConfiguration config, CancellationToken ct)
    {
        if (IsEmail(req.Email) && await users.FindByEmailAsync(req.Email.Trim()) is { EmailConfirmed: true } user)
        {
            var token = await users.GeneratePasswordResetTokenAsync(user);
            var link = $"{AppUrls.Base(config)}/app/reset-password?email={Uri.EscapeDataString(user.Email!)}&token={Uri.EscapeDataString(token)}";
            await email.SendAsync(user.Email!, $"Reset your {Brand.Name} password",
                $"Reset your password: {link}\n\nThe link works for 30 minutes. If you didn't ask for this, ignore this email.", EmailPriority.Critical, ct);
        }

        return Results.Accepted();
    }

    /// <summary>POST /api/auth/reset-password: sets a new password from a reset link.</summary>
    /// <param name="req">Email, token from the link, new password.</param>
    /// <param name="users">Identity user store.</param>
    private static async Task<IResult> Reset(ResetRequest req, UserManager<AppUser> users)
    {
        var user = IsEmail(req.Email) ? await users.FindByEmailAsync(req.Email.Trim()) : null;
        if (user is null)
        {
            return Results.Problem(statusCode: 400, title: "This link is invalid or has expired. Ask for a new one.");
        }

        var result = await users.ResetPasswordAsync(user, req.Token, req.Password);
        if (!result.Succeeded)
        {
            return result.Errors.Any(e => e.Code == "InvalidToken")
                ? Results.Problem(statusCode: 400, title: "This link is invalid or has expired. Ask for a new one.")
                : IdentityProblem(result, "password");
        }

        await users.ResetAccessFailedCountAsync(user);
        await users.SetLockoutEndDateAsync(user, null);
        return Results.NoContent();
    }

    /// <summary>GET /api/auth/me: the signed-in user, their org and role (401 when signed out).</summary>
    /// <param name="me">The current user.</param>
    /// <param name="users">Identity user store.</param>
    /// <param name="orgs">Orgs module API.</param>
    /// <param name="session">The org's two-factor rule for this user.</param>
    /// <param name="ct">Cancels the request.</param>
    private static async Task<IResult> Me(ICurrentUser me, UserManager<AppUser> users, IOrgsApi orgs, ISessionState session, CancellationToken ct)
    {
        if (!me.IsAuthenticated || await users.FindByIdAsync(me.UserId.ToString()) is not { } user)
        {
            return Results.Problem(statusCode: 401, title: "Sign in first.");
        }

        var role = await me.GetOrgRoleAsync(ct);
        return Results.Ok(new
        {
            userId = user.Id,
            name = user.DisplayName,
            email = user.Email,
            orgId = role is null ? (Guid?)null : me.OrgId,
            orgName = role is null ? null : await orgs.GetOrgNameAsync(ct),
            orgRole = role,
            permissions = role is { } r ? Permissions.Org[r] : [],
            orgLogo = role is not null && await orgs.HasLogoAsync(ct),
            theme = role is null ? null : await orgs.GetThemeAsync(ct),
            setupOpen = role is OrgRole.Owner or OrgRole.Admin && (await orgs.GetSetupAsync(ct)).Open,
            twoFactorDeadline = user.TwoFactorEnabled ? null : (await session.GetSessionAsync(ct))?.TwoFactorDeadline,
        });
    }

    /// <summary>GET /api/invites/{token}: what the invite is for, and whether the email already has an account.</summary>
    /// <param name="token">Invite token from the email link.</param>
    /// <param name="orgs">Orgs module API.</param>
    /// <param name="users">Identity user store.</param>
    /// <param name="ct">Cancels the request.</param>
    private static async Task<IResult> GetInvite(string token, IOrgsApi orgs, UserManager<AppUser> users, CancellationToken ct)
    {
        var invite = await orgs.GetInviteAsync(token, ct);
        return invite is null
            ? Results.Problem(statusCode: 404, title: "This invite link is not valid.")
            : Results.Ok(new
            {
                invite.OrgName,
                invite.Email,
                invite.Role,
                invite.InvitedBy,
                invite.IsPending,
                accountExists = await users.FindByEmailAsync(invite.Email) is not null,
            });
    }

    /// <summary>POST /api/invites/{token}/accept: joins the org (creating the account if new) and signs in.</summary>
    /// <param name="token">Invite token from the email link.</param>
    /// <param name="req">Name (new accounts) and password.</param>
    /// <param name="orgs">Orgs module API.</param>
    /// <param name="users">Identity user store.</param>
    /// <param name="signIn">Identity sign-in manager (sets the cookie).</param>
    /// <param name="ct">Cancels the request.</param>
    private static async Task<IResult> AcceptInvite(
        string token, AcceptInviteRequest req, IOrgsApi orgs, UserManager<AppUser> users, SignInManager<AppUser> signIn, CancellationToken ct)
    {
        var invite = await orgs.GetInviteAsync(token, ct);
        if (invite is null || !invite.IsPending)
        {
            return Expired(invite);
        }

        var user = await users.FindByEmailAsync(invite.Email);
        var isNew = user is null;
        if (user is null)
        {
            if (string.IsNullOrWhiteSpace(req.Name) || req.Name.Length > 100)
            {
                return Results.ValidationProblem(new Dictionary<string, string[]> { ["name"] = ["Enter your name."] });
            }

            if (!req.AcceptTerms)
            {
                return Results.ValidationProblem(new Dictionary<string, string[]> { ["acceptTerms"] = ["Please accept the Terms and Privacy Policy."] });
            }

            // The invite link proves the address, so the account starts verified.
            user = new AppUser
            {
                Id = Guid.CreateVersion7(), UserName = invite.Email, Email = invite.Email, EmailConfirmed = true, DisplayName = req.Name.Trim(),
                TermsVersion = Legal.TermsVersion, TermsAcceptedAt = DateTimeOffset.UtcNow,
            };
            var created = await users.CreateAsync(user, req.Password);
            if (!created.Succeeded)
            {
                return IdentityProblem(created, "password");
            }
        }
        else if (!(await signIn.CheckPasswordSignInAsync(user, req.Password, lockoutOnFailure: true)).Succeeded)
        {
            return Results.Problem(statusCode: 401, title: "That password doesn't match your existing account.");
        }

        var (outcome, orgId) = await orgs.AcceptInviteAsync(token, user.Id, user.DisplayName, ct);
        if (outcome != AcceptOutcome.Joined)
        {
            if (isNew)
            {
                await users.DeleteAsync(user);
            }

            return outcome == AcceptOutcome.LimitReached
                ? Results.Problem(statusCode: 409, type: "plan-limit", title: "This organization is full on the Free plan. Ask an admin to upgrade.")
                : Expired(invite);
        }

        user.LastOrgId = orgId;
        await users.UpdateAsync(user);
        if (user.TwoFactorEnabled)
        {
            // Joined, but the password alone must not open the account: the second step still has to happen.
            var step = await signIn.PasswordSignInAsync(user, req.Password, isPersistent: true, lockoutOnFailure: true);
            return step.RequiresTwoFactor ? Results.Ok(new { twoFactor = true }) : Results.NoContent(); // remembered device: signed in
        }

        await signIn.SignInAsync(user, isPersistent: true);
        return Results.NoContent();
    }

    /// <summary>Emails a verify-email link to the user.</summary>
    /// <param name="user">The new account.</param>
    /// <param name="users">Identity user store.</param>
    /// <param name="email">Email sender.</param>
    /// <param name="config">App configuration (base URL, beta codes).</param>
    /// <param name="ct">Cancels the request.</param>
    internal static async Task SendVerificationAsync(AppUser user, UserManager<AppUser> users, IEmailSender email, IConfiguration config, CancellationToken ct)
    {
        var token = await users.GenerateEmailConfirmationTokenAsync(user);
        var link = $"{AppUrls.Base(config)}/app/verify-email?userId={user.Id}&token={Uri.EscapeDataString(token)}";
        await email.SendAsync(user.Email!, $"Verify your email for {Brand.Name}",
            $"Hi {user.DisplayName},\n\nConfirm your email to finish creating your workspace: {link}\n\nThe link works for 24 hours.", EmailPriority.Critical, ct);
    }

    /// <summary>410 problem for an unknown, used or expired invite.</summary>
    /// <param name="invite">The invite, if it exists (names who to ask for a new one).</param>
    private static IResult Expired(InviteInfo? invite) => Results.Problem(statusCode: 410, type: "invite-expired",
        title: invite is null ? "This invite link is not valid." : $"This invite has expired. Ask {invite.InvitedBy} for a new one.");

    /// <summary>401 problem that doesn't say which part was wrong.</summary>
    private static IResult WrongCredentials() => Results.Problem(statusCode: 401, title: "Email or password is wrong.");

    /// <summary>Turns Identity errors into a validation problem on one form field.</summary>
    /// <param name="result">The failed Identity result.</param>
    /// <param name="field">Form field to attach the errors to.</param>
    internal static IResult IdentityProblem(IdentityResult result, string field) =>
        Results.ValidationProblem(new Dictionary<string, string[]> { [field] = result.Errors.Select(e => e.Description).ToArray() });

    /// <summary>True for a non-empty, valid-looking email address.</summary>
    /// <param name="value">Text to check.</param>
    internal static bool IsEmail(string? value) => !string.IsNullOrWhiteSpace(value) && new EmailAddressAttribute().IsValid(value);
}
