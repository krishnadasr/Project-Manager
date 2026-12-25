using System.Security.Cryptography.X509Certificates;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Threading.RateLimiting;
using Accounts;
using Accounts.Application;
using Accounts.Endpoints;
using Accounts.Infrastructure;
using Comments;
using Comments.Endpoints;
using Files;
using Files.Endpoints;
using Files.Infrastructure;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.HttpOverrides;
using Microsoft.EntityFrameworkCore;
using Orgs;
using Orgs.Endpoints;
using Notifications;
using Notifications.Endpoints;
using Platform;
using Projects;
using Projects.Endpoints;
using Tickets;
using Tickets.Endpoints;

// Host builder: configuration, services and logging.
var builder = WebApplication.CreateBuilder(args);
// PostgreSQL connection string shared by every module.
var db = builder.Configuration.GetConnectionString("Db")
    ?? throw new InvalidOperationException("ConnectionStrings:Db is missing (user-secrets or Key Vault).");

// Someone deleted the row between reading and saving it: a 409 with a clear title, not a 500.
builder.Services.AddProblemDetails(o => o.CustomizeProblemDetails = c =>
{
    if (c.Exception is DbUpdateConcurrencyException)
    {
        c.ProblemDetails.Title = "Someone else just changed or deleted this. Reload the page and try again.";
    }
});
builder.Services.AddHttpContextAccessor();
builder.Services.ConfigureHttpJsonOptions(o => o.SerializerOptions.Converters.Add(new JsonStringEnumConverter()));
builder.Services.AddPlatform();
builder.Services.AddAccountsModule(db, builder.Configuration);
builder.Services.AddOrgsModule(db);
builder.Services.AddProjectsModule(db);
builder.Services.AddTicketsModule(db);
builder.Services.AddCommentsModule(db);
builder.Services.AddNotificationsModule(db);
builder.Services.AddNotificationsRealtime(db);
builder.Services.AddFilesModule(db);

// Single-container beta (week-3 DECISIONS): the outbox worker runs inside the API instead of its own app.
if (builder.Configuration.GetValue<bool>("Outbox:RunInApi"))
{
    builder.Services.AddHostedService<OutboxWorker>();
    builder.Services.AddHostedService<FileCleanupWorker>();
    builder.Services.AddHostedService<Tickets.Application.HealthNightlyWorker>();
    builder.Services.AddHostedService<HourlyJobsWorker>();
    builder.Services.AddEmailQueueSender();
}

// Cloud: the signing-key ring in PostgreSQL is encrypted with a certificate held as a Container Apps secret (base64 PFX).
if (builder.Configuration["DataProtection:CertificatePfx"] is { Length: > 0 } pfx)
{
    builder.Services.AddDataProtection().ProtectKeysWithCertificate(
        X509CertificateLoader.LoadPkcs12(Convert.FromBase64String(pfx), builder.Configuration["DataProtection:CertificatePassword"]));
}

// Sign-in/sign-up requests allowed per client per minute.
var authLimit = builder.Configuration.GetValue("RateLimits:Auth:PermitPerMinute", 10);
// Public form posts allowed per client per minute.
var publicLimit = builder.Configuration.GetValue("RateLimits:Public:PermitPerMinute", 5);
builder.Services.AddRateLimiter(o =>
{
    o.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
    o.AddPolicy(AuthEndpoints.RateLimitPolicy, ctx => RateLimitPartition.GetFixedWindowLimiter(
        ctx.Connection.RemoteIpAddress?.ToString() ?? "unknown",
        _ => new FixedWindowRateLimiterOptions { PermitLimit = authLimit, Window = TimeSpan.FromMinutes(1) }));
    // Public marketing forms (waitlist, contact): no captcha, so a tight per-client limit.
    o.AddPolicy(PublicEndpoints.RateLimitPolicy, ctx => RateLimitPartition.GetFixedWindowLimiter(
        ctx.Connection.RemoteIpAddress?.ToString() ?? "unknown",
        _ => new FixedWindowRateLimiterOptions { PermitLimit = publicLimit, Window = TimeSpan.FromMinutes(1) }));
});

builder.WebHost.ConfigureKestrel(o => o.AddServerHeader = false);

// Container Apps ingress terminates TLS and appends the client IP: trust only the last hop it adds, so
// https is seen (Secure cookie, HSTS) and the auth rate limit counts real clients, not the proxy.
builder.Services.Configure<ForwardedHeadersOptions>(o =>
{
    o.ForwardedHeaders = ForwardedHeaders.XForwardedFor | ForwardedHeaders.XForwardedProto;
    o.ForwardLimit = 1;
    o.KnownIPNetworks.Clear();
    o.KnownProxies.Clear();
});

// The built web app: middleware and endpoints are added to it below.
var app = builder.Build();

app.UseForwardedHeaders();
if (!app.Environment.IsDevelopment()) app.UseHsts();

// The SPA's headers (CSP with the inline-script hashes) come from the same staticwebapp.config.json the build checks,
// when the image ships the SPA in wwwroot. API responses keep the strict JSON-only policy.
var spaHeaders = SpaHeaders(app.Environment.WebRootPath, FilesModule.StorageOrigin(app.Configuration));
app.Use((ctx, next) =>
{
    var h = ctx.Response.Headers;
    h.XContentTypeOptions = "nosniff";
    h.XFrameOptions = "DENY";
    h["Referrer-Policy"] = "strict-origin-when-cross-origin";
    if (spaHeaders is not null && !ctx.Request.Path.StartsWithSegments("/api"))
    {
        foreach (var (name, value) in spaHeaders)
        {
            h[name] = value;
        }
    }
    else
    {
        h.ContentSecurityPolicy = "default-src 'none'; frame-ancestors 'none'";
    }

    return next(ctx);
});

app.UseExceptionHandler(new ExceptionHandlerOptions { StatusCodeSelector = e => e is DbUpdateConcurrencyException ? StatusCodes.Status409Conflict : StatusCodes.Status500InternalServerError });
app.UseStatusCodePages();

// Week 7: the app moved under /app. Old app URLs answer 301 to their new place (beta links and emails keep working);
// app pages are never indexed.
app.Use((ctx, next) =>
{
    if (LegacyAppPath(ctx.Request.Path))
    {
        ctx.Response.StatusCode = StatusCodes.Status301MovedPermanently;
        ctx.Response.Headers.Location = $"/app{ctx.Request.Path}{ctx.Request.QueryString}";
        return Task.CompletedTask;
    }

    if (ctx.Request.Path.StartsWithSegments("/app"))
    {
        ctx.Response.Headers["X-Robots-Tag"] = "noindex, nofollow";
    }

    return next(ctx);
});

// CSRF: the auth cookie is SameSite=Lax, and every state-changing /api call must carry a custom header,
// which a cross-site form or script cannot add without a CORS preflight (no CORS is enabled).
app.Use(async (ctx, next) =>
{
    if (ctx.Request.Path.StartsWithSegments("/api") && !HttpMethods.IsGet(ctx.Request.Method) && !HttpMethods.IsHead(ctx.Request.Method)
        && !ctx.Request.Path.StartsWithSegments(Tickets.Endpoints.GitEndpoints.WebhookPath) // called by GitHub, checked by its HMAC signature
        && ctx.Request.Headers["X-Requested-With"] != "XMLHttpRequest")
    {
        await Results.Problem(statusCode: 400, title: "Missing X-Requested-With header.").ExecuteAsync(ctx);
        return;
    }

    await next(ctx);
});

app.UseExternalLoginAddress(app.Configuration);
app.UseAuthentication();
app.UseSessionGate();
app.UseAuthorization();
app.UseRateLimiter();

// Cloud: the API applies migrations on start (EF takes a database lock, so replicas wait their turn).
if (app.Environment.IsDevelopment() || app.Configuration.GetValue<bool>("Database:MigrateOnStartup"))
{
    await MigrateAsync(app.Services);
}

app.MapGet("/api/health", () => Results.Ok(new { status = "ok", brand = Brand.Name }));
// Readiness probe: the database answers. Liveness stays on /api/health so a DB blip doesn't restart the app.
app.MapGet("/api/health/ready", async (AccountsDbContext db, CancellationToken ct) =>
    await db.Database.CanConnectAsync(ct) ? Results.Ok(new { status = "ready" }) : Results.Problem(statusCode: 503, title: "Database unavailable."));
app.MapAuthEndpoints();
app.MapAccountSecurityEndpoints();
app.MapPublicEndpoints();
app.MapOrgEndpoints();
app.MapPeopleEndpoints();
app.MapOrgAdminEndpoints();
app.MapProjectEndpoints();
app.MapSearchEndpoints();
app.MapCustomFieldEndpoints();
app.MapWorkflowTemplateEndpoints();
app.MapTicketEndpoints();
app.MapTicketWorkEndpoints();
app.MapMilestoneEndpoints();
app.MapQaEndpoints();
app.MapStandupEndpoints();
app.MapSprintEndpoints();
app.MapWorkEndpoints();
app.MapInsightEndpoints();
app.MapExternalAuthEndpoints(app.Configuration);
app.MapSetupEndpoints();
app.MapSampleEndpoints();
app.MapTimeEndpoints();
app.MapCommentEndpoints();
app.MapNotificationEndpoints();
app.MapDriveEndpoints();
app.MapGitEndpoints();
app.MapViewEndpoints();
app.MapLabelEndpoints();
app.MapWorkloadEndpoints();
app.MapImportEndpoints();
app.MapExportEndpoints();

// Same-origin SPA (single-container deploy): hashed bundles cache for a year, everything else revalidates.
// Public paths serve their prerendered page (wwwroot/<path>/index.html) or the prerendered 404 with status 404;
// /app/** falls back to the client-rendered shell (index.csr.html).
if (spaHeaders is not null)
{
    var webRoot = app.Environment.WebRootPath;
    app.Use(async (ctx, next) =>
    {
        var path = ctx.Request.Path.Value ?? "/";
        if ((HttpMethods.IsGet(ctx.Request.Method) || HttpMethods.IsHead(ctx.Request.Method)) && !Path.HasExtension(path)
            && !ctx.Request.Path.StartsWithSegments("/api") && !ctx.Request.Path.StartsWithSegments("/app"))
        {
            var page = PrerenderedPage(webRoot, path);
            if (page is null)
            {
                ctx.Response.StatusCode = StatusCodes.Status404NotFound;
                ctx.Response.ContentType = "text/html; charset=utf-8";
                ctx.Response.Headers.CacheControl = "no-cache";
                await ctx.Response.SendFileAsync(Path.Combine(webRoot, "404", "index.html"));
                return;
            }

            ctx.Request.Path = page;
        }

        await next(ctx);
    });
    app.UseStaticFiles(new StaticFileOptions
    {
        OnPrepareResponse = c => c.Context.Response.Headers.CacheControl =
            c.File.Name is "index.html" or "ngsw.json" or "ngsw-worker.js" or "safety-worker.js" or "worker-basic.min.js" || !(c.File.Name.EndsWith(".js") || c.File.Name.EndsWith(".css"))
                ? "no-cache" : "public, max-age=31536000, immutable",
    });
    app.MapFallbackToFile("index.csr.html", new StaticFileOptions { OnPrepareResponse = c => c.Context.Response.Headers.CacheControl = "no-cache" });
    app.MapFallback("/api/{**rest}", () => Results.Problem(statusCode: 404, title: "Not found."));
}

await app.RunAsync();

public partial class Program
{
    /// <summary>First path segments of app pages before they moved under /app (week 7).</summary>
    private static readonly HashSet<string> LegacyAppSegments = new(StringComparer.OrdinalIgnoreCase)
    {
        "my-day", "dashboard", "projects", "tickets", "board", "backlog", "releases", "qa", "drive", "workload", "timesheet",
        "settings", "profile", "admin", "notifications", "more", "search", "dev",
        "sign-in", "sign-up", "verify-email", "forgot-password", "reset-password", "accept-invite",
    };

    /// <summary>True for an old app URL (e.g. /board/123) that now lives under /app.</summary>
    /// <param name="path">Request path.</param>
    public static bool LegacyAppPath(PathString path) =>
        path.Value is { Length: > 1 } p && LegacyAppSegments.Contains(p.Split('/', 3)[1]);

    /// <summary>The prerendered file for a public path ("/pricing" → "/pricing/index.html"), or null when there is none.</summary>
    /// <param name="webRoot">wwwroot.</param>
    /// <param name="path">Request path without a file extension.</param>
    public static string? PrerenderedPage(string webRoot, string path)
    {
        var rel = path.Trim('/');
        if (rel.Contains("..") || rel.Contains('\\'))
        {
            return null;
        }

        var file = rel.Length == 0 ? "index.html" : $"{rel}/index.html";
        return File.Exists(Path.Combine(webRoot, file)) ? $"/{file}" : null;
    }

    /// <summary>The SPA's global headers from wwwroot/staticwebapp.config.json; null when the SPA is not bundled (dev, tests).</summary>
    /// <param name="webRoot">The host's wwwroot path (may be null).</param>
    /// <param name="storageOrigin">Blob endpoint origin that replaces {storage} in the CSP (dropped when null).</param>
    public static Dictionary<string, string>? SpaHeaders(string? webRoot, string? storageOrigin)
    {
        var path = webRoot is null ? null : Path.Combine(webRoot, "staticwebapp.config.json");
        if (path is null || !File.Exists(path))
        {
            return null;
        }

        using var doc = JsonDocument.Parse(File.ReadAllText(path));
        return doc.RootElement.GetProperty("globalHeaders").EnumerateObject().ToDictionary(
            p => p.Name, p => p.Value.GetString()!.Replace(" {storage}", storageOrigin is null ? "" : " " + storageOrigin));
    }

    /// <summary>Applies every module's migrations (dev startup, tests, and cloud when Database:MigrateOnStartup is on).</summary>
    /// <param name="services">Root service provider.</param>
    public static async Task MigrateAsync(IServiceProvider services)
    {
        await using var scope = services.CreateAsyncScope();
        await scope.ServiceProvider.GetRequiredService<AccountsDbContext>().Database.MigrateAsync();
        foreach (var ctx in scope.ServiceProvider.GetServices<ModuleDbContext>())
        {
            await ctx.Database.MigrateAsync();
        }

        await Projects.Infrastructure.QaStatesUpgrade.RunAsync(services);
    }
}
