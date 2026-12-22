using System.Text.Json;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.EntityFrameworkCore;
using Platform;
using Projects.Application;
using Tickets.Application;
using Tickets.Domain;
using Tickets.Infrastructure;

namespace Tickets.Endpoints;

/// <summary>A repo to link to the project.</summary>
/// <param name="InstallationId">The org's installation that can see it.</param>
/// <param name="ExternalId">The repo id on the Git host.</param>
public sealed record GitRepoRequest(long InstallationId, string? ExternalId);

/// <summary>FR-15.4 rules for a project.</summary>
/// <param name="PrOpened">PR opened (not draft) → In review.</param>
/// <param name="PrMerged">PR merged → Ready for QA.</param>
/// <param name="BranchCreated">First branch → In progress.</param>
/// <param name="PrOpenedStatusId">Target status of "PR opened" (null = default by name; in a reply, null = "Not set").</param>
/// <param name="PrMergedStatusId">Target status of "PR merged".</param>
/// <param name="BranchStatusId">Target status of "first branch".</param>
public sealed record GitAutomationRequest(bool PrOpened, bool PrMerged, bool BranchCreated, Guid? PrOpenedStatusId = null, Guid? PrMergedStatusId = null, Guid? BranchStatusId = null);

/// <summary>
/// FR-15: GitHub App install, repo links and automation per project (connect/disconnect = project.settings.edit: PM, Org Owner, Org Admin),
/// the signed webhook, a ticket's Development data and board indicators. No token is ever stored or returned.
/// </summary>
public static class GitEndpoints
{
    /// <summary>Webhook path (exempt from the X-Requested-With check: GitHub calls it, and its HMAC signature is the check).</summary>
    public const string WebhookPath = "/api/integrations/github/webhook";

    private const int MaxBody = 5 * 1024 * 1024;
    private static readonly TimeSpan MaxAge = TimeSpan.FromHours(24);

    /// <summary>Maps the Git routes.</summary>
    /// <param name="app">The route builder.</param>
    public static void MapGitEndpoints(this IEndpointRouteBuilder app)
    {
        app.MapPost(WebhookPath, Webhook);
        app.MapGet("/api/integrations/github/callback", Callback);

        var g = app.MapGroup("/api/projects/{projectId:guid}/integrations/github");
        g.MapGet("/", Status).RequireProjectPermission(Permissions.ProjectView);
        g.MapPost("/connect", Connect).RequireProjectPermission(Permissions.ProjectSettingsEdit);
        g.MapGet("/available", Available).RequireProjectPermission(Permissions.ProjectSettingsEdit);
        g.MapPost("/repos", LinkRepo).RequireProjectPermission(Permissions.ProjectSettingsEdit);
        g.MapDelete("/repos/{repoId:guid}", UnlinkRepo).RequireProjectPermission(Permissions.ProjectSettingsEdit);
        g.MapPut("/automation", SetAutomation).RequireProjectPermission(Permissions.ProjectSettingsEdit);
        app.MapGet("/api/projects/{projectId:guid}/git/indicators", Indicators).RequireProjectPermission(Permissions.ProjectView);
        app.MapGet("/api/tickets/{id:guid}/development", Development);
        app.MapGet("/api/org/integrations", async (IGitProvider provider, TicketsDbContext db, CancellationToken ct) => Results.Ok(new
        {
            provider.Configured,
            Installations = await db.GitInstallations.OrderBy(i => i.Account).Select(i => new { i.InstallationId, i.Account, i.ConnectedAt }).ToListAsync(ct),
            Repos = await db.GitRepos.OrderBy(r => r.FullName).Select(r => new { r.Id, r.FullName, r.Url, Projects = db.GitRepoLinks.Count(l => l.RepoId == r.Id) }).ToListAsync(ct),
        })).RequireOrgPermission(Permissions.OrgAdmin);
    }

    /// <summary>
    /// POST webhook: signature (401) → delivery id seen before (202, not processed again) → too old (400) → stored and handed to the outbox (202).
    /// Unknown installations are acknowledged and dropped.
    /// </summary>
    private static async Task<IResult> Webhook(HttpRequest req, IGitProvider provider, TicketsDbContext db, TenantContext tenant, TimeProvider time, CancellationToken ct)
    {
        if (req.ContentLength > MaxBody)
        {
            return Results.Problem(statusCode: 413, title: "Payload too large.");
        }

        using var buffer = new MemoryStream();
        await req.Body.CopyToAsync(buffer, ct);
        var body = buffer.ToArray();
        if (body.Length > MaxBody)
        {
            return Results.Problem(statusCode: 413, title: "Payload too large.");
        }

        if (!provider.VerifySignature(body, req.Headers["X-Hub-Signature-256"]))
        {
            return Results.Problem(statusCode: 401, title: "Bad signature.");
        }

        var id = req.Headers["X-GitHub-Delivery"].ToString();
        var eventName = req.Headers["X-GitHub-Event"].ToString();
        if (id.Length is 0 or > 100 || eventName.Length is 0 or > 100)
        {
            return Results.Problem(statusCode: 400, title: "Missing delivery headers.");
        }

        if (await db.GitDeliveries.AnyAsync(d => d.Id == id, ct))
        {
            return Results.Accepted(); // replay: already stored, never processed twice
        }

        JsonElement payload;
        try
        {
            using var json = JsonDocument.Parse(body);
            payload = json.RootElement.Clone();
        }
        catch (JsonException)
        {
            return Results.Problem(statusCode: 400, title: "Body is not JSON.");
        }

        var now = time.GetUtcNow();
        if (provider.EventTime(payload) is { } at && at < now - MaxAge)
        {
            return Results.Problem(statusCode: 400, title: "Delivery is too old.");
        }

        Guid? orgId = provider.InstallationOf(payload) is { } installation
            ? await db.GitInstallations.IgnoreQueryFilters().Where(i => i.InstallationId == installation).Select(i => (Guid?)i.OrgId).FirstOrDefaultAsync(ct)
            : null;
        var known = orgId is not null && provider.Parse(eventName, payload) is not null;
        using (tenant.Use(orgId ?? Guid.Empty))
        {
            db.GitDeliveries.Add(new GitDelivery
            {
                Id = id, Event = eventName, OrgId = orgId, Payload = known ? System.Text.Encoding.UTF8.GetString(body) : "", ReceivedAt = now, ProcessedAt = known ? null : now,
            });
            if (known)
            {
                db.Outbox.Add(new GitDeliveryReceived(id));
            }

            try
            {
                await db.SaveChangesAsync(ct);
            }
            catch (DbUpdateException)
            {
                // the same delivery arrived twice at once: the other request stored it
            }
        }

        return Results.Accepted();
    }

    /// <summary>POST …/connect: the install URL, with a signed state (org, project, user) valid for 30 minutes.</summary>
    private static IResult Connect(Guid projectId, IGitProvider provider, IDataProtectionProvider protection, ICurrentUser me)
    {
        if (!provider.Configured)
        {
            return Results.Problem(statusCode: 409, title: $"{provider.Name} isn't set up on this server yet.");
        }

        var state = Protector(protection).Protect($"{me.OrgId}|{projectId}|{me.UserId}", TimeSpan.FromMinutes(30));
        return Results.Ok(new { Url = provider.InstallUrl(state) });
    }

    /// <summary>
    /// GET callback from the install page. Checks the state, that the same user still may edit the project's settings, and (with the OAuth code)
    /// that the GitHub user really has this installation, then records it for the org. An installation belongs to one org only.
    /// </summary>
    private static async Task<IResult> Callback(
        long? installation_id, string? code, string? state, IGitProvider provider, IDataProtectionProvider protection, ICurrentUser me,
        IProjectAccess access, TicketsDbContext db, IAuditLog audit, TimeProvider time, CancellationToken ct)
    {
        if (!me.IsAuthenticated)
        {
            return Results.Problem(statusCode: 401, title: "Sign in first.");
        }

        string[] parts;
        try
        {
            parts = Protector(protection).Unprotect(state ?? "").Split('|');
        }
        catch (System.Security.Cryptography.CryptographicException)
        {
            return Results.Problem(statusCode: 400, title: "This link has expired. Start again from project settings.");
        }

        if (parts.Length != 3 || !Guid.TryParse(parts[1], out var projectId) || parts[0] != me.OrgId.ToString() || parts[2] != me.UserId.ToString())
        {
            return Results.Problem(statusCode: 400, title: "This link was started by someone else.");
        }

        var back = $"/app/projects/{projectId}/settings/integrations";
        if (await access.GetAsync(projectId, ct) is not { } a || !a.Can(Permissions.ProjectSettingsEdit))
        {
            return PermissionFilters.NotFound();
        }

        if (installation_id is not { } installationId || string.IsNullOrEmpty(code))
        {
            return Results.Redirect($"{back}?github=cancelled");
        }

        var (ok, account) = await provider.VerifyInstallationAsync(code, installationId, ct);
        if (!ok)
        {
            return Results.Redirect($"{back}?github=denied");
        }

        var existing = await db.GitInstallations.IgnoreQueryFilters().FirstOrDefaultAsync(i => i.InstallationId == installationId, ct);
        if (existing is not null && existing.OrgId != me.OrgId)
        {
            return Results.Redirect($"{back}?github=other-org");
        }

        if (existing is null)
        {
            db.GitInstallations.Add(new GitInstallation { InstallationId = installationId, Account = Cut(account ?? "", 100), ConnectedBy = me.UserId, ConnectedAt = time.GetUtcNow() });
            await db.SaveChangesAsync(ct);
            await audit.WriteAsync(AuditActions.IntegrationConnected, "GitHub", account, ct: ct);
        }

        return Results.Redirect($"{back}?github=connected");
    }

    /// <summary>GET …/integrations/github: setup state, linked repos and rules (no tokens, ever).</summary>
    private static async Task<IResult> Status(Guid projectId, HttpContext http, IGitProvider provider, TicketsDbContext db, IProjectsApi projects, CancellationToken ct)
    {
        var rules = await db.GitAutomations.FirstOrDefaultAsync(r => r.ProjectId == projectId, ct);
        var statuses = await projects.GetStatusesAsync(projectId, ct);
        var repoIds = db.GitRepoLinks.Where(l => l.ProjectId == projectId).Select(l => l.RepoId);
        return Results.Ok(new
        {
            Provider = provider.Name,
            provider.Configured,
            CanManage = http.ProjectAccess().Can(Permissions.ProjectSettingsEdit),
            Installations = await db.GitInstallations.OrderBy(i => i.Account).Select(i => new { i.InstallationId, i.Account }).ToListAsync(ct),
            Repos = await db.GitRepos.Where(r => repoIds.Contains(r.Id)).OrderBy(r => r.FullName).Select(r => new { r.Id, r.FullName, r.Url }).ToListAsync(ct),
            Automation = Reply(rules ?? new GitAutomation { ProjectId = projectId }, statuses),
            Statuses = statuses.Select(s => new { s.Id, s.Name }),
        });
    }

    /// <summary>GET …/available: repos the org's installations can see, not linked to this project yet.</summary>
    private static async Task<IResult> Available(Guid projectId, IGitProvider provider, TicketsDbContext db, CancellationToken ct)
    {
        var linked = await db.GitRepos.Where(r => db.GitRepoLinks.Any(l => l.RepoId == r.Id && l.ProjectId == projectId)).Select(r => r.ExternalId).ToListAsync(ct);
        var result = new List<object>();
        foreach (var i in await db.GitInstallations.Select(i => i.InstallationId).ToListAsync(ct))
        {
            result.AddRange((await provider.ListReposAsync(i, ct)).Where(r => !linked.Contains(r.ExternalId))
                .Select(r => new { InstallationId = i, r.ExternalId, r.FullName, r.Url }));
        }

        return Results.Ok(result);
    }

    /// <summary>POST …/repos: links a repo of the org's installation (checked against the host) and fetches its recent data.</summary>
    private static async Task<IResult> LinkRepo(Guid projectId, GitRepoRequest req, IGitProvider provider, TicketsDbContext db, CancellationToken ct)
    {
        if (!await db.GitInstallations.AnyAsync(i => i.InstallationId == req.InstallationId, ct))
        {
            return PermissionFilters.NotFound(); // not this org's installation
        }

        if ((await provider.ListReposAsync(req.InstallationId, ct)).FirstOrDefault(r => r.ExternalId == req.ExternalId) is not { } found)
        {
            return Results.ValidationProblem(new Dictionary<string, string[]> { ["externalId"] = ["The app can't see this repo. Add it to the installation on GitHub."] });
        }

        var repo = await db.GitRepos.FirstOrDefaultAsync(r => r.ExternalId == found.ExternalId, ct);
        if (repo is null)
        {
            repo = new GitRepo { InstallationId = req.InstallationId, ExternalId = found.ExternalId, FullName = found.FullName, Url = found.Url };
            db.GitRepos.Add(repo);
        }

        if (!await db.GitRepoLinks.AnyAsync(l => l.RepoId == repo.Id && l.ProjectId == projectId, ct))
        {
            db.GitRepoLinks.Add(new GitRepoLink { RepoId = repo.Id, ProjectId = projectId });
            db.Outbox.Add(new GitRepoLinked(repo.Id));
        }

        await db.SaveChangesAsync(ct);
        return Results.Ok(new { repo.Id, repo.FullName, repo.Url });
    }

    /// <summary>DELETE …/repos/{repoId}: unlinks the repo from this project (its Git data stops showing on the project's tickets).</summary>
    private static async Task<IResult> UnlinkRepo(Guid projectId, Guid repoId, TicketsDbContext db, CancellationToken ct)
    {
        var n = await db.GitRepoLinks.Where(l => l.RepoId == repoId && l.ProjectId == projectId).ExecuteDeleteAsync(ct);
        return n == 0 ? PermissionFilters.NotFound() : Results.NoContent();
    }

    /// <summary>PUT …/automation: the project's FR-15.4 rules.</summary>
    private static async Task<IResult> SetAutomation(Guid projectId, GitAutomationRequest req, TicketsDbContext db, IProjectsApi projects, CancellationToken ct)
    {
        var statuses = await projects.GetStatusesAsync(projectId, ct);
        if (new[] { req.PrOpenedStatusId, req.PrMergedStatusId, req.BranchStatusId }.Any(id => id is { } x && statuses.All(s => s.Id != x)))
        {
            return Results.ValidationProblem(new Dictionary<string, string[]> { ["status"] = ["Pick a status of this project's workflow."] });
        }

        var rules = await db.GitAutomations.FirstOrDefaultAsync(r => r.ProjectId == projectId, ct);
        if (rules is null)
        {
            rules = new GitAutomation { ProjectId = projectId };
            db.GitAutomations.Add(rules);
        }

        (rules.PrOpened, rules.PrMerged, rules.BranchCreated) = (req.PrOpened, req.PrMerged, req.BranchCreated);
        (rules.PrOpenedStatusId, rules.PrMergedStatusId, rules.BranchStatusId) = (req.PrOpenedStatusId, req.PrMergedStatusId, req.BranchStatusId);
        await db.SaveChangesAsync(ct);
        return Results.Ok(Reply(rules, statuses));
    }

    /// <summary>The rules with each effective target (null = "Not set": nothing picked and no status matches by name).</summary>
    private static GitAutomationRequest Reply(GitAutomation r, IReadOnlyList<StatusInfo> statuses)
    {
        var (opened, merged, branch) = r.Targets(statuses);
        return new(r.PrOpened, r.PrMerged, r.BranchCreated, opened?.Id, merged?.Id, branch?.Id);
    }

    /// <summary>GET /api/tickets/{id}/development: branches, PRs, last 10 commits, build status and cycle stamps (FR-15.3, FR-15.5).</summary>
    private static async Task<IResult> Development(Guid id, TicketsDbContext db, IProjectAccess access, CancellationToken ct)
    {
        var t = await db.Tickets.Where(x => x.Id == id).Select(x => new { x.ProjectId, x.FirstCommitAt, x.PrOpenedAt, x.PrMergedAt, x.VerifiedAt }).FirstOrDefaultAsync(ct);
        if (t is null || await access.GetAsync(t.ProjectId, ct) is null)
        {
            return PermissionFilters.NotFound();
        }

        // Only repos still linked to the ticket's project.
        var repos = await db.GitRepos.Where(r => db.GitRepoLinks.Any(l => l.RepoId == r.Id && l.ProjectId == t.ProjectId)).ToDictionaryAsync(r => r.Id, ct);
        var links = db.GitLinks.Where(l => l.TicketId == id);
        var branches = await db.GitBranches.Where(b => repos.Keys.Contains(b.RepoId) && links.Any(l => l.Kind == "branch" && l.ItemId == b.Id))
            .OrderByDescending(b => b.CreatedAt).ToListAsync(ct);
        var prs = await db.GitPullRequests.Where(p => repos.Keys.Contains(p.RepoId) && links.Any(l => l.Kind == "pr" && l.ItemId == p.Id))
            .OrderByDescending(p => p.UpdatedAt).ToListAsync(ct);
        var commits = await db.GitCommits.Where(c => repos.Keys.Contains(c.RepoId) && links.Any(l => l.Kind == "commit" && l.ItemId == c.Id))
            .OrderByDescending(c => c.At).Take(10).ToListAsync(ct);
        var shas = prs.Select(p => p.HeadSha).Concat(commits.Take(1).Select(c => c.Sha)).ToList();
        var checks = (await db.GitChecks.Where(c => shas.Contains(c.Sha)).Select(c => new { c.Sha, c.Status }).ToListAsync(ct))
            .ToLookup(c => c.Sha, c => c.Status);
        var latest = prs.FirstOrDefault(p => p.State == "open")?.HeadSha ?? commits.FirstOrDefault()?.Sha;

        return Results.Ok(new
        {
            Branches = branches.Select(b => new { b.Name, Deleted = b.DeletedAt != null, Repo = repos[b.RepoId].FullName, Url = $"{repos[b.RepoId].Url}/tree/{Uri.EscapeDataString(b.Name)}" }),
            PullRequests = prs.Select(p => new
            {
                p.Number, p.Title, State = p.MergedAt != null ? "merged" : p.State, p.Draft, p.Review, p.Author, p.Url, p.MergedAt,
                Repo = repos[p.RepoId].FullName, Build = Build(checks[p.HeadSha]),
            }),
            Commits = commits.Select(c => new { Sha = c.Sha[..Math.Min(7, c.Sha.Length)], c.Message, c.Author, c.At, c.Url }),
            Build = latest is null ? null : Build(checks[latest]),
            Cycle = new { t.FirstCommitAt, t.PrOpenedAt, t.PrMergedAt, t.VerifiedAt },
        });
    }

    /// <summary>GET …/git/indicators: per ticket with PRs, the most advanced PR state and the open PRs' build, for board cards.</summary>
    private static async Task<IResult> Indicators(Guid projectId, TicketsDbContext db, CancellationToken ct)
    {
        var repoIds = db.GitRepoLinks.Where(l => l.ProjectId == projectId).Select(l => l.RepoId);
        var rows = await (from l in db.GitLinks
                          join t in db.Tickets on l.TicketId equals t.Id
                          join p in db.GitPullRequests on l.ItemId equals p.Id
                          where l.Kind == "pr" && t.ProjectId == projectId && repoIds.Contains(p.RepoId)
                          select new { l.TicketId, p.State, p.Draft, Merged = p.MergedAt != null, p.HeadSha }).ToListAsync(ct);
        var shas = rows.Where(r => r.State == "open").Select(r => r.HeadSha).Distinct().ToList();
        var checks = (await db.GitChecks.Where(c => shas.Contains(c.Sha)).Select(c => new { c.Sha, c.Status }).ToListAsync(ct)).ToLookup(c => c.Sha, c => c.Status);
        return Results.Ok(rows.GroupBy(r => r.TicketId).Select(g => new
        {
            TicketId = g.Key,
            Pr = g.Any(r => r.State == "open" && !r.Draft) ? "open" : g.Any(r => r.State == "open") ? "draft" : g.Any(r => r.Merged) ? "merged" : "closed",
            Build = Build(g.Where(r => r.State == "open").SelectMany(r => checks[r.HeadSha])),
        }));
    }

    /// <summary>One status from many checks: any failed → failed, any running → running, else passed; null when there are none.</summary>
    internal static string? Build(IEnumerable<string> statuses)
    {
        var all = statuses.ToList();
        return all.Count == 0 ? null : all.Contains("failed") ? "failed" : all.Contains("running") ? "running" : "passed";
    }

    private static ITimeLimitedDataProtector Protector(IDataProtectionProvider p) => p.CreateProtector("git-install").ToTimeLimitedDataProtector();

    private static string Cut(string s, int max) => s.Length > max ? s[..max] : s;
}
