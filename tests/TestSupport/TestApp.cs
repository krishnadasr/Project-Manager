using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.RegularExpressions;
using Accounts.Infrastructure;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Platform;

namespace TestSupport;

/// <summary>The app clock: real time unless a test pins <see cref="Now"/> (date edges such as 19:00 UTC = next day in IST).</summary>
public sealed class TestClock : TimeProvider
{
    /// <summary>Pinned instant, or null for real time.</summary>
    public DateTimeOffset? Now { get; set; }

    public override DateTimeOffset GetUtcNow() => Now ?? base.GetUtcNow();
}

/// <summary>Captures emails instead of sending them.</summary>
public sealed class CapturedEmails : IEmailSender
{
    private readonly List<(string To, string Subject, string Body)> _sent = [];

    public Task SendAsync(string to, string subject, string body, CancellationToken ct = default)
    {
        lock (_sent)
        {
            _sent.Add((to, subject, body));
        }

        return Task.CompletedTask;
    }

    /// <summary>Every email sent to this address so far.</summary>
    public IReadOnlyList<(string To, string Subject, string Body)> To(string to)
    {
        lock (_sent)
        {
            return _sent.Where(e => e.To.Equals(to, StringComparison.OrdinalIgnoreCase)).ToList();
        }
    }

    /// <summary>The query string of the link in the latest email to this address.</summary>
    public Dictionary<string, string> LastLink(string to)
    {
        string body;
        lock (_sent)
        {
            body = _sent.Last(e => e.To == to.ToLowerInvariant()).Body;
        }

        var url = new Uri(Regex.Match(body, @"https?://\S+").Value);
        return url.Query.TrimStart('?').Split('&').Select(p => p.Split('=', 2))
            .ToDictionary(p => p[0], p => Uri.UnescapeDataString(p[1]));
    }
}

/// <summary>
/// The real API (all modules, cookies, filters) on a fresh, migrated database per test class.
/// Server comes from PM_TEST_DB (CI) or the local docker compose db.
/// </summary>
public sealed class TestApp : WebApplicationFactory<Program>, IAsyncLifetime
{
    public const string Password = "correct horse battery";

    /// <summary>Product operator (Admin:Emails): sees the waitlist and contact inbox.</summary>
    public const string OperatorEmail = "operator@ops.test";

    /// <summary>Receives contact-form emails (Marketing:OwnerEmail).</summary>
    public const string OwnerEmail = "owner@ops.test";

    private readonly string _cs = TestDb.NewConnectionString();

    public CapturedEmails Emails { get; } = new();

    /// <summary>In-memory blob storage for Drive and attachments.</summary>
    public MemoryFileStore Blobs { get; } = new();

    /// <summary>The clock every service reads (TimeProvider).</summary>
    public TestClock Clock { get; } = new();

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseEnvironment("Testing");
        builder.UseSetting("ConnectionStrings:Db", _cs);
        builder.UseSetting("RateLimits:Auth:PermitPerMinute", "100000");
        builder.UseSetting("RateLimits:Public:PermitPerMinute", "100000");
        builder.UseSetting("Admin:Emails", OperatorEmail);
        builder.UseSetting("Marketing:OwnerEmail", OwnerEmail);
        builder.UseSetting("GitHub:WebhookSecret", GitHubKit.Secret);
        builder.ConfigureTestServices(s =>
        {
            s.AddSingleton<IEmailSender>(Emails);
            s.AddSingleton<Files.Infrastructure.IFileStore>(Blobs);
            s.AddSingleton<TimeProvider>(Clock);
        });
    }

    public Task InitializeAsync() => Program.MigrateAsync(Services);

    async Task IAsyncLifetime.DisposeAsync()
    {
        await using (var scope = Services.CreateAsyncScope())
        {
            await scope.ServiceProvider.GetRequiredService<AccountsDbContext>().Database.EnsureDeletedAsync();
        }

        await DisposeAsync();
    }

    /// <summary>A browser-like client: keeps cookies and sends the CSRF header. Redirects (signed file links) are returned, not followed.</summary>
    public HttpClient Client()
    {
        var client = CreateClient(new WebApplicationFactoryClientOptions { HandleCookies = true, AllowAutoRedirect = false });
        client.DefaultRequestHeaders.Add("X-Requested-With", "XMLHttpRequest");
        return client;
    }

    /// <summary>Signs up a new Owner of a new org, verifies the email and returns their signed-in client.</summary>
    public async Task<HttpClient> SignUpAsync(string name, string email, string org = "Acme Dev")
    {
        var client = Client();
        var signUp = await client.PostAsJsonAsync("/api/auth/signup", new { name, email, password = Password, orgName = org, acceptTerms = true });
        Assert.Equal(HttpStatusCode.Accepted, signUp.StatusCode);
        var link = Emails.LastLink(email);
        var verify = await client.PostAsJsonAsync("/api/auth/verify-email", new { userId = link["userId"], token = link["token"] });
        Assert.Equal(HttpStatusCode.NoContent, verify.StatusCode);
        return client;
    }

    /// <summary>Invites the email to the admin's org and accepts as a new account. Returns the newcomer's signed-in client.</summary>
    public async Task<HttpClient> InviteAndJoinAsync(HttpClient admin, string name, string email, OrgRole role)
    {
        var invite = await admin.PostAsJsonAsync("/api/org/invites", new { email, role = role.ToString() });
        Assert.Equal(HttpStatusCode.NoContent, invite.StatusCode);
        return await AcceptLatestInviteAsync(name, email);
    }

    public async Task<HttpClient> AcceptLatestInviteAsync(string name, string email)
    {
        var client = Client();
        var token = Emails.LastLink(email)["token"];
        var accept = await client.PostAsJsonAsync($"/api/invites/{Uri.EscapeDataString(token)}/accept", new { name, password = Password, acceptTerms = true });
        Assert.Equal(HttpStatusCode.NoContent, accept.StatusCode);
        await DrainOutboxAsync();
        return client;
    }

    /// <summary>Creates a Scrum project (org-visible unless said otherwise) and returns its id.</summary>
    public static async Task<Guid> CreateProjectAsync(HttpClient client, string name, string key, string visibility = "Org", object[]? people = null)
    {
        var res = await client.PostAsJsonAsync("/api/projects", new
        {
            template = "Scrum", name, key, sprintLengthWeeks = 2, estimates = "PointsAndHours", visibility, people = people ?? [],
        });
        Assert.Equal(HttpStatusCode.Created, res.StatusCode);
        return (await res.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("id").GetGuid();
    }

    /// <summary>Runs the outbox handlers now (the worker does this every 2 s in real life).</summary>
    public Task<int> DrainOutboxAsync() => OutboxProcessor.DrainAsync(Services);
}
