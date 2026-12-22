using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Configuration;
using Platform;
using Tickets.Application;
using Tickets.Domain;

namespace Tickets.Infrastructure;

/// <summary>
/// GitHub App (not an OAuth app): least privilege, per-repo install, short-lived installation tokens, signed webhooks.
/// Read-only permissions: Metadata, Contents, Pull requests, Checks, Commit statuses. Plain HttpClient + RS256 JWT with built-in crypto.
/// Config GitHub: AppId, AppSlug, PrivateKey (PEM), WebhookSecret, ClientId, ClientSecret; ApiBase / WebBase for tests.
/// Installation tokens live only in memory, until 5 minutes before they expire. Nothing is stored.
/// </summary>
internal sealed class GitHubProvider(IHttpClientFactory http, IMemoryCache cache, IConfiguration config, TimeProvider time) : IGitProvider
{
    /// <summary>Named HttpClient.</summary>
    public const string Client = "github";

    private IConfigurationSection Settings => config.GetSection("GitHub");

    /// <inheritdoc />
    public string Name => "GitHub";

    /// <inheritdoc />
    public bool Configured => new[] { "AppId", "AppSlug", "PrivateKey", "WebhookSecret" }.All(k => !string.IsNullOrWhiteSpace(Settings[k]));

    /// <inheritdoc />
    public string InstallUrl(string state) => $"{WebBase}apps/{Settings["AppSlug"]}/installations/new?state={Uri.EscapeDataString(state)}";

    private string WebBase => (Settings["WebBase"] ?? "https://github.com/").TrimEnd('/') + "/";

    /// <inheritdoc />
    public bool VerifySignature(byte[] body, string? signature)
    {
        if (Settings["WebhookSecret"] is not { Length: > 0 } secret || signature is null || !signature.StartsWith("sha256=", StringComparison.Ordinal))
        {
            return false;
        }

        byte[] given;
        try
        {
            given = Convert.FromHexString(signature["sha256=".Length..]);
        }
        catch (FormatException)
        {
            return false;
        }

        return CryptographicOperations.FixedTimeEquals(given, HMACSHA256.HashData(Encoding.UTF8.GetBytes(secret), body));
    }

    /// <inheritdoc />
    public async Task<(bool Ok, string? Account)> VerifyInstallationAsync(string code, long installationId, CancellationToken ct)
    {
        var client = http.CreateClient(Client);
        using var exchange = new HttpRequestMessage(HttpMethod.Post, $"{WebBase}login/oauth/access_token")
        {
            Content = new FormUrlEncodedContent(new Dictionary<string, string>
            {
                ["client_id"] = Settings["ClientId"] ?? "", ["client_secret"] = Settings["ClientSecret"] ?? "", ["code"] = code,
            }),
        };
        exchange.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("application/json"));
        using var res = await client.SendAsync(exchange, ct);
        var json = await res.Content.ReadFromJsonAsync<JsonElement>(ct);
        if (!res.IsSuccessStatusCode || Str(json, "access_token") is not { Length: > 0 } userToken)
        {
            return (false, null);
        }

        // The user's token proves they can see this installation; it is used for this one call and dropped.
        var installations = await GetAsync($"user/installations?per_page=100", userToken, ct);
        var match = installations.GetProperty("installations").EnumerateArray().FirstOrDefault(i => i.GetProperty("id").GetInt64() == installationId);
        return match.ValueKind == JsonValueKind.Object ? (true, Str(match.GetProperty("account"), "login")) : (false, null);
    }

    /// <inheritdoc />
    public async Task<IReadOnlyList<GitRepoRef>> ListReposAsync(long installationId, CancellationToken ct)
    {
        var json = await GetAsync("installation/repositories?per_page=100", await InstallationTokenAsync(installationId, ct), ct);
        return [.. json.GetProperty("repositories").EnumerateArray().Select(Repo)];
    }

    /// <inheritdoc />
    public async Task<GitEvent> FetchRecentAsync(long installationId, GitRepoRef repo, CancellationToken ct)
    {
        var token = await InstallationTokenAsync(installationId, ct);
        var r = $"repos/{repo.FullName}";
        var since = time.GetUtcNow().AddDays(-7);
        var prs = (await GetAsync($"{r}/pulls?state=all&sort=updated&direction=desc&per_page=30", token, ct)).EnumerateArray()
            .Select(Pr).Where(p => p.UpdatedAt >= since.AddDays(-7)).ToList();
        var reviews = new List<GitReviewData>();
        var checks = new List<GitCheckData>();
        foreach (var pr in prs.Where(p => p.State == "open").Take(10))
        {
            if ((await GetAsync($"{r}/pulls/{pr.Number}/reviews?per_page=100", token, ct)).EnumerateArray()
                .Select(x => Str(x, "state")?.ToLowerInvariant()).LastOrDefault(s => s is "approved" or "changes_requested") is { } review)
            {
                reviews.Add(new GitReviewData(pr.Number, review));
            }

            checks.AddRange((await GetAsync($"{r}/commits/{pr.HeadSha}/check-runs?per_page=100", token, ct)).GetProperty("check_runs").EnumerateArray().Select(CheckRun));
            checks.AddRange((await GetAsync($"{r}/commits/{pr.HeadSha}/status", token, ct)).GetProperty("statuses").EnumerateArray().Select(Status));
        }

        var now = time.GetUtcNow();
        var branches = (await GetAsync($"{r}/branches?per_page=100", token, ct)).EnumerateArray().Select(b => new GitBranchData(Str(b, "name")!, false, now)).ToList();
        var commits = (await GetAsync($"{r}/commits?since={Uri.EscapeDataString(since.ToString("O"))}&per_page=50", token, ct)).EnumerateArray()
            .Select(c => new GitCommitData(Str(c, "sha")!, Str(c.GetProperty("commit"), "message") ?? "", Str(c.GetProperty("commit").GetProperty("author"), "name") ?? "",
                Str(c, "html_url") ?? "", Date(c.GetProperty("commit").GetProperty("author"), "date") ?? now, null)).ToList();
        return new GitEvent(installationId, repo, branches, commits, prs, reviews, checks);
    }

    /// <inheritdoc />
    public long? InstallationOf(JsonElement payload) =>
        payload.TryGetProperty("installation", out var i) && i.TryGetProperty("id", out var id) && id.TryGetInt64(out var v) ? v : null;

    /// <inheritdoc />
    public DateTimeOffset? EventTime(JsonElement p) =>
        P(p, "pull_request", "updated_at") ?? P(p, "review", "submitted_at") ?? P(p, "check_run", "completed_at") ?? P(p, "check_run", "started_at")
        ?? P(p, "check_suite", "updated_at") ?? Date(p, "updated_at"); // not head_commit: a push may carry old commits

    /// <inheritdoc />
    public GitEvent? Parse(string eventName, JsonElement p)
    {
        if (InstallationOf(p) is not { } installation)
        {
            return null;
        }

        var repo = p.TryGetProperty("repository", out var rp) ? Repo(rp) : null;
        var now = time.GetUtcNow();
        GitEvent E(IReadOnlyList<GitBranchData>? b = null, IReadOnlyList<GitCommitData>? c = null, IReadOnlyList<GitPrData>? pr = null,
            IReadOnlyList<GitReviewData>? rv = null, IReadOnlyList<GitCheckData>? ch = null) => new(installation, repo, b ?? [], c ?? [], pr ?? [], rv ?? [], ch ?? []);

        switch (eventName)
        {
            case "push" when Str(p, "ref") is { } r && r.StartsWith("refs/heads/", StringComparison.Ordinal):
                var branch = r["refs/heads/".Length..];
                var deleted = p.TryGetProperty("deleted", out var d) && d.GetBoolean();
                var created = p.TryGetProperty("created", out var cr) && cr.GetBoolean();
                var commits = p.TryGetProperty("commits", out var cs) && cs.ValueKind == JsonValueKind.Array
                    ? cs.EnumerateArray().Select(c => new GitCommitData(Str(c, "id")!, Str(c, "message") ?? "",
                        Str(c.GetProperty("author"), "username") ?? Str(c.GetProperty("author"), "name") ?? "", Str(c, "url") ?? "", Date(c, "timestamp") ?? now, branch)).ToList()
                    : [];
                return E(deleted || created ? [new GitBranchData(branch, deleted, now)] : [], commits);
            case "create" or "delete" when Str(p, "ref_type") == "branch" && Str(p, "ref") is { } name:
                return E([new GitBranchData(name, eventName == "delete", now)]);
            case "pull_request":
                return E(pr: [Pr(p.GetProperty("pull_request"))]);
            case "pull_request_review" when Str(p.GetProperty("review"), "state")?.ToLowerInvariant() is "approved" or "changes_requested":
                var pull = Pr(p.GetProperty("pull_request"));
                return E(pr: [pull], rv: [new GitReviewData(pull.Number, Str(p.GetProperty("review"), "state")!.ToLowerInvariant())]);
            case "check_run":
                return E(ch: [CheckRun(p.GetProperty("check_run"))]);
            case "check_suite":
                var suite = p.GetProperty("check_suite");
                return E(ch: [new GitCheckData(Str(suite, "head_sha")!, $"{App(suite)} suite", CheckState(Str(suite, "status"), Str(suite, "conclusion")))]);
            case "status":
                return E(ch: [Status(p)]);
            case "installation" when Str(p, "action") is "deleted" or "suspend":
                return new GitEvent(installation, null, [], [], [], [], [], Uninstalled: true);
            case "installation_repositories" when p.TryGetProperty("repositories_removed", out var removed) && removed.GetArrayLength() > 0:
                return new GitEvent(installation, null, [], [], [], [], [], RemovedRepos: [.. removed.EnumerateArray().Select(x => x.GetProperty("id").GetRawText())]);
            default:
                return null;
        }
    }

    /// <summary>A repository object → its reference.</summary>
    private static GitRepoRef Repo(JsonElement r) => new(r.GetProperty("id").GetRawText(), Str(r, "full_name")!, Str(r, "html_url") ?? "");

    /// <summary>A pull request object → PR data.</summary>
    private GitPrData Pr(JsonElement x) => new(
        x.GetProperty("number").GetInt32(), Str(x, "title") ?? "", Str(x, "body"), Str(x, "state") ?? "open",
        x.TryGetProperty("draft", out var d) && d.ValueKind == JsonValueKind.True, Date(x, "merged_at"),
        Str(x.GetProperty("user"), "login") ?? "", Str(x, "html_url") ?? "", Str(x.GetProperty("head"), "ref") ?? "", Str(x.GetProperty("head"), "sha") ?? "",
        Date(x, "created_at") ?? time.GetUtcNow(), Date(x, "updated_at") ?? time.GetUtcNow());

    /// <summary>A check run → check (named app/job so several CI apps don't overwrite each other).</summary>
    private static GitCheckData CheckRun(JsonElement x) => new(Str(x, "head_sha")!, $"{App(x)}/{Str(x, "name")}", CheckState(Str(x, "status"), Str(x, "conclusion")));

    /// <summary>A commit status → check.</summary>
    private static GitCheckData Status(JsonElement x) =>
        new(Str(x, "sha") ?? "", Str(x, "context") ?? "status", Str(x, "state") switch { "success" => "passed", "failure" or "error" => "failed", _ => "running" });

    /// <summary>Check run/suite status + conclusion → passed / failed / running.</summary>
    private static string CheckState(string? status, string? conclusion) => status != "completed" ? "running"
        : conclusion is "success" or "neutral" or "skipped" ? "passed" : "failed";

    /// <summary>The CI app's name.</summary>
    private static string App(JsonElement x) => x.TryGetProperty("app", out var a) && a.ValueKind == JsonValueKind.Object ? Str(a, "name") ?? "app" : "app";

    private static string? Str(JsonElement x, string name) => x.ValueKind == JsonValueKind.Object && x.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() : null;

    private static DateTimeOffset? Date(JsonElement x, string name) => Str(x, name) is { } s && DateTimeOffset.TryParse(s, out var d) ? d : null;

    private static DateTimeOffset? P(JsonElement x, string obj, string name) => x.TryGetProperty(obj, out var o) ? Date(o, name) : null;

    /// <summary>GET against the API with a bearer token.</summary>
    private async Task<JsonElement> GetAsync(string path, string token, CancellationToken ct)
    {
        using var req = new HttpRequestMessage(HttpMethod.Get, ApiBase + path);
        req.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        using var res = await http.CreateClient(Client).SendAsync(req, ct);
        res.EnsureSuccessStatusCode();
        return await res.Content.ReadFromJsonAsync<JsonElement>(ct);
    }

    private string ApiBase => (Settings["ApiBase"] ?? "https://api.github.com/").TrimEnd('/') + "/";

    /// <summary>An installation token from memory, or a new one (cached until 5 minutes before it expires; never stored).</summary>
    private async Task<string> InstallationTokenAsync(long installationId, CancellationToken ct) =>
        (await cache.GetOrCreateAsync($"github-token:{installationId}", async entry =>
        {
            using var req = new HttpRequestMessage(HttpMethod.Post, $"{ApiBase}app/installations/{installationId}/access_tokens");
            req.Headers.Authorization = new AuthenticationHeaderValue("Bearer", AppJwt());
            using var res = await http.CreateClient(Client).SendAsync(req, ct);
            res.EnsureSuccessStatusCode();
            var json = await res.Content.ReadFromJsonAsync<JsonElement>(ct);
            entry.AbsoluteExpiration = (Date(json, "expires_at") ?? time.GetUtcNow().AddMinutes(30)).AddMinutes(-5);
            return Str(json, "token")!;
        }))!;

    /// <summary>App JWT (RS256, 9 minutes, issued 60 s back for clock drift), signed with the app's private key.</summary>
    private string AppJwt()
    {
        var now = time.GetUtcNow().ToUnixTimeSeconds();
        static string B64(byte[] b) => Convert.ToBase64String(b).TrimEnd('=').Replace('+', '-').Replace('/', '_');
        var head = B64(JsonSerializer.SerializeToUtf8Bytes(new { alg = "RS256", typ = "JWT" }));
        var body = B64(JsonSerializer.SerializeToUtf8Bytes(new { iat = now - 60, exp = now + 540, iss = Settings["AppId"] }));
        using var rsa = RSA.Create();
        rsa.ImportFromPem(Settings["PrivateKey"]!.Replace("\\n", "\n")); // Container Apps secrets often hold the PEM on one line
        return $"{head}.{body}.{B64(rsa.SignData(Encoding.ASCII.GetBytes($"{head}.{body}"), HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1))}";
    }

    /// <summary>Default headers for the named client.</summary>
    /// <param name="client">The client.</param>
    internal static void Configure(HttpClient client)
    {
        client.DefaultRequestHeaders.UserAgent.Add(new ProductInfoHeaderValue(Brand.Name.Replace(' ', '-'), "1.0"));
        client.DefaultRequestHeaders.Accept.Add(new MediaTypeWithQualityHeaderValue("application/vnd.github+json"));
        client.DefaultRequestHeaders.Add("X-GitHub-Api-Version", "2022-11-28");
        client.Timeout = TimeSpan.FromSeconds(20);
    }
}
