using System.Text.Json.Serialization;
using System.Threading.RateLimiting;
using Accounts;
using Accounts.Endpoints;
using Accounts.Infrastructure;
using Comments;
using Comments.Endpoints;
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

builder.Services.AddProblemDetails();
builder.Services.AddHttpContextAccessor();
builder.Services.ConfigureHttpJsonOptions(o => o.SerializerOptions.Converters.Add(new JsonStringEnumConverter()));
builder.Services.AddPlatform();
builder.Services.AddAccountsModule(db);
builder.Services.AddOrgsModule(db);
builder.Services.AddProjectsModule(db);
builder.Services.AddTicketsModule(db);
builder.Services.AddCommentsModule(db);
builder.Services.AddNotificationsModule(db);
builder.Services.AddNotificationsRealtime(db);

// Sign-in/sign-up requests allowed per client per minute.
var authLimit = builder.Configuration.GetValue("RateLimits:Auth:PermitPerMinute", 10);
builder.Services.AddRateLimiter(o =>
{
    o.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
    o.AddPolicy(AuthEndpoints.RateLimitPolicy, ctx => RateLimitPartition.GetFixedWindowLimiter(
        ctx.Connection.RemoteIpAddress?.ToString() ?? "unknown",
        _ => new FixedWindowRateLimiterOptions { PermitLimit = authLimit, Window = TimeSpan.FromMinutes(1) }));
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

// The API only serves JSON: no sniffing, no framing, no referrer leaks.
app.Use((ctx, next) =>
{
    var h = ctx.Response.Headers;
    h.XContentTypeOptions = "nosniff";
    h.XFrameOptions = "DENY";
    h["Referrer-Policy"] = "strict-origin-when-cross-origin";
    h.ContentSecurityPolicy = "default-src 'none'; frame-ancestors 'none'";
    return next(ctx);
});

app.UseExceptionHandler();
app.UseStatusCodePages();

// CSRF: the auth cookie is SameSite=Lax, and every state-changing /api call must carry a custom header,
// which a cross-site form or script cannot add without a CORS preflight (no CORS is enabled).
app.Use(async (ctx, next) =>
{
    if (ctx.Request.Path.StartsWithSegments("/api") && !HttpMethods.IsGet(ctx.Request.Method) && !HttpMethods.IsHead(ctx.Request.Method)
        && ctx.Request.Headers["X-Requested-With"] != "XMLHttpRequest")
    {
        await Results.Problem(statusCode: 400, title: "Missing X-Requested-With header.").ExecuteAsync(ctx);
        return;
    }

    await next(ctx);
});

app.UseAuthentication();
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
app.MapOrgEndpoints();
app.MapProjectEndpoints();
app.MapTicketEndpoints();
app.MapWorkEndpoints();
app.MapCommentEndpoints();
app.MapNotificationEndpoints();

await app.RunAsync();

public partial class Program
{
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
    }
}
