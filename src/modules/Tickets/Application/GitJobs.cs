using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Platform;
using Projects.Domain;
using Tickets.Domain;
using Tickets.Infrastructure;

namespace Tickets.Application;

/// <summary>Processes a stored webhook delivery in the outbox worker (the webhook itself only verified, stored and answered 202).</summary>
internal sealed class GitDeliveryHandler(TicketsDbContext db, IGitProvider provider, GitSync sync, TimeProvider time) : IOutboxHandler<GitDeliveryReceived>
{
    /// <summary>Parses and applies the delivery once; the payload is cleared afterwards.</summary>
    public async Task HandleAsync(GitDeliveryReceived message, Guid messageId, CancellationToken ct)
    {
        var delivery = await db.GitDeliveries.FirstOrDefaultAsync(d => d.Id == message.DeliveryId && d.ProcessedAt == null, ct);
        if (delivery is null)
        {
            return;
        }

        using (var json = JsonDocument.Parse(delivery.Payload))
        {
            if (provider.Parse(delivery.Event, json.RootElement) is { } e)
            {
                await sync.ApplyAsync(e, ct);
            }
        }

        (delivery.ProcessedAt, delivery.Payload) = (time.GetUtcNow(), "");
        await db.SaveChangesAsync(ct);
    }
}

/// <summary>On connect: fetch the newly linked repo's recent data so tickets show it at once.</summary>
internal sealed class GitRepoLinkedHandler(TicketsDbContext db, IGitProvider provider, GitSync sync) : IOutboxHandler<GitRepoLinked>
{
    /// <summary>One reconciliation pass for the repo.</summary>
    public async Task HandleAsync(GitRepoLinked message, Guid messageId, CancellationToken ct)
    {
        if (provider.Configured && await db.GitRepos.FirstOrDefaultAsync(r => r.Id == message.RepoId, ct) is { } repo)
        {
            await sync.ApplyAsync(await provider.FetchRecentAsync(repo.InstallationId, new GitRepoRef(repo.ExternalId, repo.FullName, repo.Url), ct), ct);
        }
    }
}

/// <summary>New projects get the PR rules on (FR-15.4); projects from before Week 10 have no row, so all rules stay off.</summary>
internal sealed class GitAutomationDefaults(TicketsDbContext db) : IOutboxHandler<ProjectCreated>
{
    /// <summary>Adds the default row once.</summary>
    public async Task HandleAsync(ProjectCreated message, Guid messageId, CancellationToken ct)
    {
        if (!await db.GitAutomations.AnyAsync(a => a.ProjectId == message.ProjectId, ct))
        {
            db.GitAutomations.Add(new GitAutomation { ProjectId = message.ProjectId, PrOpened = true, PrMerged = true });
            await db.SaveChangesAsync(ct);
        }
    }
}

/// <summary>
/// Every hour: recent branches, PRs and checks of every linked repo, to fill webhooks we missed (GitHub doesn't retry, and the app scales to zero).
/// One failing repo doesn't stop the others.
/// </summary>
internal sealed partial class GitReconcileJob(IServiceProvider services, ILogger<GitReconcileJob> log) : IHourlyJob
{
    /// <summary>One pass.</summary>
    public async Task RunAsync(DateTimeOffset now, CancellationToken ct)
    {
        List<GitRepo> repos;
        await using (var scope = services.CreateAsyncScope())
        {
            if (!scope.ServiceProvider.GetRequiredService<IGitProvider>().Configured)
            {
                return;
            }

            var db = scope.ServiceProvider.GetRequiredService<TicketsDbContext>();
            repos = await db.GitRepos.IgnoreQueryFilters().AsNoTracking()
                .Where(r => db.GitRepoLinks.IgnoreQueryFilters().Any(l => l.RepoId == r.Id)).ToListAsync(ct); // only repos some project still uses
        }

        foreach (var repo in repos)
        {
            await using var scope = services.CreateAsyncScope();
            using var asOrg = scope.ServiceProvider.GetRequiredService<TenantContext>().Use(repo.OrgId);
            try
            {
                var e = await scope.ServiceProvider.GetRequiredService<IGitProvider>().FetchRecentAsync(repo.InstallationId, new GitRepoRef(repo.ExternalId, repo.FullName, repo.Url), ct);
                await scope.ServiceProvider.GetRequiredService<GitSync>().ApplyAsync(e, ct);
            }
            catch (Exception ex) when (ex is HttpRequestException or JsonException or KeyNotFoundException or InvalidOperationException)
            {
                LogFailed(ex, repo.FullName);
            }
        }
    }

    [LoggerMessage(LogLevel.Warning, "GitHub reconciliation failed for {Repo}")]
    private partial void LogFailed(Exception ex, string repo);
}
