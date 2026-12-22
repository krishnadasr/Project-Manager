using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Platform;
using Projects.Infrastructure;
using Tickets.Domain;
using Tickets.Infrastructure;

namespace TestSupport;

/// <summary>Week 10 Git tests: an installed repo without calling GitHub, and signed webhook deliveries.</summary>
public static class GitHubKit
{
    /// <summary>Webhook secret the test host is configured with.</summary>
    public const string Secret = "test-webhook-secret";

    /// <summary>Records an installation of the projects' org and links one repo to the projects (what the install callback + picker do).</summary>
    /// <param name="app">The test host.</param>
    /// <param name="installationId">GitHub installation id (unique per test).</param>
    /// <param name="repoId">GitHub repo id (unique per test).</param>
    /// <param name="projectIds">Projects of one org to link.</param>
    public static async Task SeedRepoAsync(TestApp app, long installationId, string repoId, params Guid[] projectIds)
    {
        await using var scope = app.Services.CreateAsyncScope();
        var orgId = await scope.ServiceProvider.GetRequiredService<ProjectsDbContext>().Projects.IgnoreQueryFilters()
            .Where(p => p.Id == projectIds[0]).Select(p => p.OrgId).SingleAsync();
        using var asOrg = scope.ServiceProvider.GetRequiredService<TenantContext>().Use(orgId);
        var db = scope.ServiceProvider.GetRequiredService<TicketsDbContext>();
        db.GitInstallations.Add(new GitInstallation { InstallationId = installationId, Account = "acme", ConnectedAt = DateTimeOffset.UtcNow });
        var repo = new GitRepo { InstallationId = installationId, ExternalId = repoId, FullName = $"acme/app-{repoId}", Url = $"https://github.com/acme/app-{repoId}" };
        db.GitRepos.Add(repo);
        foreach (var p in projectIds)
        {
            db.GitRepoLinks.Add(new GitRepoLink { RepoId = repo.Id, ProjectId = p });
        }

        await db.SaveChangesAsync();
    }

    /// <summary>Posts a delivery the way GitHub does (no cookie, no CSRF header), signed with <paramref name="secret"/>.</summary>
    /// <param name="app">The test host.</param>
    /// <param name="eventName">X-GitHub-Event.</param>
    /// <param name="payload">Body.</param>
    /// <param name="deliveryId">X-GitHub-Delivery; null = a new one.</param>
    /// <param name="secret">Signing secret; another value makes a bad signature.</param>
    public static async Task<HttpResponseMessage> SendAsync(TestApp app, string eventName, object payload, string? deliveryId = null, string secret = Secret)
    {
        var body = JsonSerializer.SerializeToUtf8Bytes(payload);
        using var req = new HttpRequestMessage(HttpMethod.Post, "/api/integrations/github/webhook") { Content = new ByteArrayContent(body) };
        req.Content.Headers.ContentType = new("application/json");
        req.Headers.Add("X-GitHub-Event", eventName);
        req.Headers.Add("X-GitHub-Delivery", deliveryId ?? Guid.NewGuid().ToString());
        req.Headers.Add("X-Hub-Signature-256", "sha256=" + Convert.ToHexStringLower(HMACSHA256.HashData(Encoding.UTF8.GetBytes(secret), body)));
        var res = await app.CreateClient().SendAsync(req);
        await app.DrainOutboxAsync();
        return res;
    }

    /// <summary>A pull_request payload.</summary>
    public static object Pr(long installationId, string repoId, int number, string title, string headRef, string state = "open", bool draft = false, bool merged = false) => new
    {
        action = merged ? "closed" : "opened",
        installation = new { id = installationId },
        repository = Repo(repoId),
        pull_request = new
        {
            number, title, body = (string?)null, state, draft, merged_at = merged ? Now() : null,
            user = new { login = "dev" }, html_url = $"https://github.com/acme/app-{repoId}/pull/{number}",
            head = new { @ref = headRef, sha = $"sha-{repoId}-{number}" }, created_at = Now(), updated_at = Now(),
        },
    };

    /// <summary>A push payload with one commit.</summary>
    public static object Push(long installationId, string repoId, string branch, string sha, string message, bool created = false) => new
    {
        @ref = $"refs/heads/{branch}",
        created,
        deleted = false,
        installation = new { id = installationId },
        repository = Repo(repoId),
        commits = new[] { new { id = sha, message, author = new { name = "Dev", username = "dev" }, url = $"https://github.com/acme/app-{repoId}/commit/{sha}", timestamp = Now() } },
    };

    /// <summary>A ticket's Development data.</summary>
    /// <param name="client">Signed-in client.</param>
    /// <param name="ticketId">The ticket.</param>
    public static Task<JsonElement> DevelopmentAsync(HttpClient client, Guid ticketId) => client.GetFromJsonAsync<JsonElement>($"/api/tickets/{ticketId}/development");

    private static object Repo(string repoId) => new { id = long.Parse(repoId, System.Globalization.CultureInfo.InvariantCulture), full_name = $"acme/app-{repoId}", html_url = $"https://github.com/acme/app-{repoId}" };

    private static string Now() => DateTimeOffset.UtcNow.ToString("O");
}
