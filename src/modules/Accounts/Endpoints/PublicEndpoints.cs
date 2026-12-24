using System.ComponentModel.DataAnnotations;
using System.Security.Cryptography;
using System.Text;
using Accounts.Infrastructure;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Routing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;
using Orgs.Application;
using Platform;

namespace Accounts.Endpoints;

/// <summary>Waitlist form. Website is a honeypot: people never see it, bots fill it.</summary>
/// <param name="Email">Email address.</param>
/// <param name="TeamSize">Team size bracket.</param>
/// <param name="Role">Their role.</param>
/// <param name="Plan">Plan they asked about, or empty.</param>
/// <param name="Website">Honeypot.</param>
public sealed record WaitlistRequest(string Email, string TeamSize, string Role, string? Plan = null, string? Website = null);
/// <summary>Waitlist confirm link token.</summary>
/// <param name="Token">Token from the email.</param>
public sealed record WaitlistConfirmRequest(string Token);
/// <summary>Contact form. Website is a honeypot.</summary>
/// <param name="Name">Sender name.</param>
/// <param name="Email">Sender email.</param>
/// <param name="Message">The message.</param>
/// <param name="Website">Honeypot.</param>
public sealed record ContactRequest(string Name, string Email, string Message, string? Website = null);
/// <summary>Delete-account confirmation.</summary>
/// <param name="Password">Current password.</param>
public sealed record DeleteAccountRequest(string Password);

/// <summary>Marketing forms (waitlist, contact), the operator's view of them, and the user's own data (export, delete).</summary>
public static partial class PublicEndpoints
{
    /// <summary>Rate-limit policy for the public forms.</summary>
    public const string RateLimitPolicy = "public";

    /// <summary>Team size brackets the waitlist form offers.</summary>
    private static readonly string[] TeamSizes = ["1–5", "6–10", "11–25", "26–50", "51+"];

    /// <summary>Maps /api/public/*, /api/admin/waitlist and /api/me/*.</summary>
    /// <param name="app">The route builder.</param>
    public static void MapPublicEndpoints(this IEndpointRouteBuilder app)
    {
        var pub = app.MapGroup("/api/public").RequireRateLimiting(RateLimitPolicy);
        pub.MapPost("/waitlist", JoinWaitlist);
        pub.MapPost("/waitlist/confirm", ConfirmWaitlist);
        pub.MapPost("/contact", Contact);

        app.MapGet("/api/admin/inbox", Inbox);
        app.MapGet("/api/admin/activation", async (int? days, ICurrentUser me, UserManager<AppUser> users, IConfiguration config, IOrgsApi orgs, CancellationToken ct) =>
            await IsOperatorAsync(me, users, config)
                ? Results.Ok(await orgs.GetFunnelAsync(days is > 0 and <= 3650 ? DateTimeOffset.UtcNow.AddDays(-days.Value) : DateTimeOffset.UnixEpoch, ct))
                : Results.Problem(statusCode: 404, title: "Not found."));
        app.MapGet("/api/me/export", Export);
        app.MapPost("/api/me/delete", Delete).RequireRateLimiting(AuthEndpoints.RateLimitPolicy);
    }

    /// <summary>POST /api/public/waitlist: one row per email; the first sign-up gets a confirm email, repeats and bots get the same 202 and nothing else.</summary>
    /// <param name="req">The form.</param>
    /// <param name="db">Accounts database.</param>
    /// <param name="email">Email sender.</param>
    /// <param name="config">App configuration (base URL).</param>
    /// <param name="ct">Cancels the request.</param>
    private static async Task<IResult> JoinWaitlist(WaitlistRequest req, AccountsDbContext db, IEmailSender email, IConfiguration config, CancellationToken ct)
    {
        if (!string.IsNullOrEmpty(req.Website))
        {
            return Results.Accepted(); // honeypot: dropped without a word
        }

        var errors = new Dictionary<string, string[]>();
        if (!IsEmail(req.Email))
        {
            errors["email"] = ["Enter a valid email address."];
        }

        if (!TeamSizes.Contains(req.TeamSize))
        {
            errors["teamSize"] = ["Choose your team size."];
        }

        if (string.IsNullOrWhiteSpace(req.Role) || req.Role.Length > 60)
        {
            errors["role"] = ["Choose your role."];
        }

        if (errors.Count > 0)
        {
            return Results.ValidationProblem(errors);
        }

        var address = req.Email.Trim().ToLowerInvariant();
        if (await db.Waitlist.AnyAsync(w => w.Email == address, ct))
        {
            return Results.Accepted(); // duplicate: one row, no second email, same answer (no probing)
        }

        var plan = (req.Plan ?? "").Trim();
        var token = Convert.ToBase64String(RandomNumberGenerator.GetBytes(32)).TrimEnd('=').Replace('+', '-').Replace('/', '_');
        db.Waitlist.Add(new WaitlistEntry
        {
            Email = address, TeamSize = req.TeamSize, Role = req.Role.Trim(), Plan = plan.Length > 20 ? plan[..20] : plan,
            ConfirmTokenHash = Hash(token),
        });
        try
        {
            await db.SaveChangesAsync(ct);
        }
        catch (DbUpdateException)
        {
            return Results.Accepted(); // the same email raced in twice: the unique index kept one row
        }

        await email.SendAsync(address, $"Confirm your place on the {Brand.Name} beta waitlist",
            $"Confirm your email to join the {Brand.Name} beta waitlist: {AppUrls.Base(config)}/join-beta?confirm={token}\n\nIf you didn't sign up, ignore this email.", EmailPriority.Critical, ct);
        return Results.Accepted();
    }

    /// <summary>POST /api/public/waitlist/confirm: double opt-in step.</summary>
    /// <param name="req">Token from the email link.</param>
    /// <param name="db">Accounts database.</param>
    /// <param name="ct">Cancels the request.</param>
    private static async Task<IResult> ConfirmWaitlist(WaitlistConfirmRequest req, AccountsDbContext db, CancellationToken ct)
    {
        var hash = Hash(req.Token ?? "");
        var entry = await db.Waitlist.FirstOrDefaultAsync(w => w.ConfirmTokenHash == hash, ct);
        if (entry is null)
        {
            return Results.Problem(statusCode: 400, title: "This link is not valid. Join the waitlist again.");
        }

        entry.ConfirmedAt ??= DateTimeOffset.UtcNow;
        await db.SaveChangesAsync(ct);
        return Results.NoContent();
    }

    /// <summary>POST /api/public/contact: saves the message and emails it to the owner (Marketing:OwnerEmail).</summary>
    /// <param name="req">The form.</param>
    /// <param name="db">Accounts database.</param>
    /// <param name="email">Email sender.</param>
    /// <param name="config">App configuration.</param>
    /// <param name="log">Logger (no owner address configured).</param>
    /// <param name="ct">Cancels the request.</param>
    private static async Task<IResult> Contact(
        ContactRequest req, AccountsDbContext db, IEmailSender email, IConfiguration config, ILogger<ContactMessage> log, CancellationToken ct)
    {
        if (!string.IsNullOrEmpty(req.Website))
        {
            return Results.Accepted();
        }

        var errors = new Dictionary<string, string[]>();
        if (string.IsNullOrWhiteSpace(req.Name) || req.Name.Length > 100)
        {
            errors["name"] = ["Enter your name."];
        }

        if (!IsEmail(req.Email))
        {
            errors["email"] = ["Enter a valid email address."];
        }

        if (string.IsNullOrWhiteSpace(req.Message) || req.Message.Length > 4000)
        {
            errors["message"] = ["Write a message (up to 4000 characters)."];
        }

        if (errors.Count > 0)
        {
            return Results.ValidationProblem(errors);
        }

        var msg = new ContactMessage { Name = req.Name.Trim(), Email = req.Email.Trim(), Message = req.Message.Trim() };
        db.ContactMessages.Add(msg);
        await db.SaveChangesAsync(ct);
        if (config["Marketing:OwnerEmail"] is { Length: > 0 } owner)
        {
            await email.SendAsync(owner, $"{Brand.Name} contact form: {msg.Name}", $"From: {msg.Name} <{msg.Email}>\n\n{msg.Message}", ct);
        }
        else
        {
            LogNoOwner(log);
        }

        return Results.Accepted();
    }

    /// <summary>GET /api/admin/inbox: waitlist and contact messages, for the product operators (Admin:Emails) only; 404 for anyone else.</summary>
    /// <param name="me">The current user.</param>
    /// <param name="users">Identity user store.</param>
    /// <param name="db">Accounts database.</param>
    /// <param name="config">App configuration.</param>
    /// <param name="emailQueue">Email queue numbers (pending, failed, sent last hour).</param>
    /// <param name="ct">Cancels the request.</param>
    private static async Task<IResult> Inbox(ICurrentUser me, UserManager<AppUser> users, AccountsDbContext db, IConfiguration config, IEmailQueueStats emailQueue, CancellationToken ct)
    {
        if (!await IsOperatorAsync(me, users, config))
        {
            return Results.Problem(statusCode: 404, title: "Not found.");
        }

        return Results.Ok(new
        {
            waitlist = await db.Waitlist.OrderByDescending(w => w.CreatedAt).Take(500)
                .Select(w => new { w.Email, w.TeamSize, w.Role, w.Plan, confirmed = w.ConfirmedAt != null, w.CreatedAt }).ToListAsync(ct),
            contact = await db.ContactMessages.OrderByDescending(c => c.CreatedAt).Take(200)
                .Select(c => new { c.Name, c.Email, c.Message, c.CreatedAt }).ToListAsync(ct),
            emailQueue = await emailQueue.GetAsync(ct),
        });
    }

    /// <summary>True when the signed-in user's email is in Admin:Emails (comma-separated; product operators, not org admins).</summary>
    /// <param name="me">The current user.</param>
    /// <param name="users">Identity user store.</param>
    /// <param name="config">App configuration.</param>
    internal static async Task<bool> IsOperatorAsync(ICurrentUser me, UserManager<AppUser> users, IConfiguration config)
    {
        var operators = (config["Admin:Emails"] ?? "").Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        return me.IsAuthenticated && operators.Length > 0 && await users.FindByIdAsync(me.UserId.ToString()) is { EmailConfirmed: true } user
            && operators.Contains(user.Email, StringComparer.OrdinalIgnoreCase);
    }

    /// <summary>GET /api/me/export: the signed-in user's own data from every module, as a JSON download.</summary>
    /// <param name="me">The current user.</param>
    /// <param name="users">Identity user store.</param>
    /// <param name="modules">Every module's personal-data part.</param>
    /// <param name="ct">Cancels the request.</param>
    private static async Task<IResult> Export(ICurrentUser me, UserManager<AppUser> users, IEnumerable<IPersonalData> modules, CancellationToken ct)
    {
        if (!me.IsAuthenticated || await users.FindByIdAsync(me.UserId.ToString()) is not { } user)
        {
            return Results.Problem(statusCode: 401, title: "Sign in first.");
        }

        var data = new Dictionary<string, object>
        {
            ["exportedAt"] = DateTimeOffset.UtcNow,
            ["account"] = new { user.Id, name = user.DisplayName, user.Email, user.EmailConfirmed, user.TermsVersion, user.TermsAcceptedAt },
        };
        foreach (var m in modules)
        {
            data[m.Section] = await m.ExportAsync(user.Id, ct);
        }

        return Results.Json(data, statusCode: 200, contentType: "application/json");
    }

    /// <summary>
    /// POST /api/me/delete: deletes the signed-in account after a password check. Refused (409) while the user is the only Owner of an org.
    /// The account is anonymized (no name, email or password left); shared work stays with the org under "Deleted user".
    /// </summary>
    /// <param name="req">Current password.</param>
    /// <param name="me">The current user.</param>
    /// <param name="users">Identity user store.</param>
    /// <param name="signIn">Sign-in manager (checks the password, signs out).</param>
    /// <param name="orgs">Orgs module API.</param>
    /// <param name="modules">Every module's personal-data part.</param>
    /// <param name="ct">Cancels the request.</param>
    private static async Task<IResult> Delete(
        DeleteAccountRequest req, ICurrentUser me, UserManager<AppUser> users, SignInManager<AppUser> signIn,
        Orgs.Application.IOrgsApi orgs, IEnumerable<IPersonalData> modules, CancellationToken ct)
    {
        if (!me.IsAuthenticated || await users.FindByIdAsync(me.UserId.ToString()) is not { } user)
        {
            return Results.Problem(statusCode: 401, title: "Sign in first.");
        }

        if (!(await signIn.CheckPasswordSignInAsync(user, req.Password ?? "", lockoutOnFailure: true)).Succeeded)
        {
            return Results.Problem(statusCode: 401, title: "That password is not right.");
        }

        if (await orgs.IsSoleOwnerAsync(user.Id, ct))
        {
            return Results.Problem(statusCode: 409, type: "sole-owner",
                title: "You are the only Owner of an organization. Make another member Owner first, then delete your account.");
        }

        foreach (var m in modules)
        {
            await m.EraseAsync(user.Id, ct);
        }

        var gone = $"deleted-{user.Id:N}@deleted.invalid";
        user.DisplayName = PersonalData.DeletedName;
        user.Email = user.UserName = gone;
        user.NormalizedEmail = user.NormalizedUserName = gone.ToUpperInvariant();
        user.EmailConfirmed = false;
        user.PasswordHash = null;
        user.PhoneNumber = null;
        user.LastOrgId = null;
        user.LockoutEnabled = true;
        user.LockoutEnd = DateTimeOffset.MaxValue;
        await users.UpdateAsync(user);
        await users.UpdateSecurityStampAsync(user); // ends sessions on other devices
        await signIn.SignOutAsync();
        return Results.NoContent();
    }

    /// <summary>SHA-256 (hex) of a token.</summary>
    /// <param name="token">The token.</param>
    private static string Hash(string token) => Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(token)));

    /// <summary>True for a non-empty, valid-looking email address.</summary>
    /// <param name="value">Text to check.</param>
    private static bool IsEmail(string? value) => !string.IsNullOrWhiteSpace(value) && value.Length <= 254 && new EmailAddressAttribute().IsValid(value);

    /// <summary>Contact message saved but not emailed: Marketing:OwnerEmail is not set.</summary>
    /// <param name="log">Logger.</param>
    [LoggerMessage(Level = LogLevel.Warning, Message = "Contact message saved; Marketing:OwnerEmail is not set, so no email was sent.")]
    private static partial void LogNoOwner(ILogger log);
}
