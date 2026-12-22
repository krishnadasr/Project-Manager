using Microsoft.EntityFrameworkCore;
using Projects.Application;
using Projects.Domain;
using Tickets.Domain;
using Tickets.Infrastructure;

namespace Tickets.Application;

/// <summary>
/// Applies a <see cref="GitEvent"/> (webhook or reconciliation) inside the current org: stores branches, commits, PRs and checks,
/// links them to tickets whose keys appear (FR-15.2/15.3), runs the project's automation (FR-15.4) and records cycle-time stamps (FR-15.5).
/// Idempotent: replays and reconciliation of data already seen change nothing.
/// </summary>
public sealed class GitSync(TicketsDbContext db, IProjectsApi projects, TimeProvider time)
{
    /// <summary>Actor name in History for automatic moves.</summary>
    public const string Actor = "GitHub";

    /// <summary>Applies the event. Returns the tickets it touched.</summary>
    /// <param name="e">What happened.</param>
    /// <param name="ct">Cancels the work.</param>
    public async Task<IReadOnlyCollection<Guid>> ApplyAsync(GitEvent e, CancellationToken ct)
    {
        if (e.Uninstalled || e.RemovedRepos is { Count: > 0 })
        {
            await RemoveAsync(e, ct);
            return [];
        }

        if (e.Repo is null || await db.GitRepos.FirstOrDefaultAsync(r => r.ExternalId == e.Repo.ExternalId && r.InstallationId == e.InstallationId, ct) is not { } repo)
        {
            return []; // repo not used by any project of this org
        }

        (repo.FullName, repo.Url) = (e.Repo.FullName, e.Repo.Url); // renames
        var projectIds = await db.GitRepoLinks.Where(l => l.RepoId == repo.Id).Select(l => l.ProjectId).ToListAsync(ct);
        var keys = new Dictionary<string, Guid>();
        foreach (var p in projectIds)
        {
            if (await projects.GetKeyAsync(p, ct) is { } key)
            {
                keys[key] = p;
            }
        }

        var keySet = keys.Keys.ToHashSet();
        var touched = new HashSet<Guid>();
        var now = time.GetUtcNow();

        foreach (var b in e.Branches)
        {
            var row = await db.GitBranches.FirstOrDefaultAsync(x => x.RepoId == repo.Id && x.Name == b.Name, ct);
            if (row is null)
            {
                row = new GitBranch { RepoId = repo.Id, Name = Cut(b.Name, 250), CreatedAt = b.At };
                db.GitBranches.Add(row);
            }

            row.DeletedAt = b.Deleted ? row.DeletedAt ?? b.At : null;
            await LinkAsync(row.Id, "branch", GitKeys.Find(keySet, b.Name), keys, touched, ct);
        }

        foreach (var c in e.Commits)
        {
            var row = await db.GitCommits.FirstOrDefaultAsync(x => x.RepoId == repo.Id && x.Sha == c.Sha, ct);
            if (row is null)
            {
                row = new GitCommit { RepoId = repo.Id, Sha = c.Sha, Message = Cut(c.Message.Split('\n')[0], 300), Author = Cut(c.Author, 100), Url = Cut(c.Url, 300), At = c.At };
                db.GitCommits.Add(row);
            }

            // A commit links by a key in its message, or in the name of the branch it was pushed to.
            foreach (var t in await LinkAsync(row.Id, "commit", GitKeys.Find(keySet, c.Message, c.Branch), keys, touched, ct))
            {
                t.FirstCommitAt = t.FirstCommitAt is { } f && f <= c.At ? f : c.At;
            }
        }

        foreach (var p in e.PullRequests)
        {
            var row = await db.GitPullRequests.FirstOrDefaultAsync(x => x.RepoId == repo.Id && x.Number == p.Number, ct);
            if (row is null)
            {
                row = new GitPullRequest
                {
                    RepoId = repo.Id, Number = p.Number, OpenedAt = p.OpenedAt, Title = "", State = "", Author = "", Url = "", HeadRef = "", HeadSha = "",
                };
                db.GitPullRequests.Add(row);
            }
            else if (row.UpdatedAt > p.UpdatedAt)
            {
                continue; // an older delivery arrived late: keep the newer state
            }

            (row.Title, row.State, row.Draft, row.MergedAt, row.Author, row.Url, row.HeadRef, row.HeadSha, row.UpdatedAt) =
                (Cut(p.Title, 300), p.State, p.Draft, p.MergedAt, Cut(p.Author, 100), Cut(p.Url, 300), Cut(p.HeadRef, 250), p.HeadSha, p.UpdatedAt);
            await LinkAsync(row.Id, "pr", GitKeys.Find(keySet, p.Title, p.Body, p.HeadRef), keys, touched, ct);
        }

        foreach (var r in e.Reviews)
        {
            if (await db.GitPullRequests.FirstOrDefaultAsync(x => x.RepoId == repo.Id && x.Number == r.PrNumber, ct) is { } pr)
            {
                pr.Review = r.State;
            }
        }

        foreach (var c in e.Checks.Where(c => c.Sha.Length > 0))
        {
            var row = await db.GitChecks.FirstOrDefaultAsync(x => x.RepoId == repo.Id && x.Sha == c.Sha && x.Name == c.Name, ct);
            if (row is null)
            {
                db.GitChecks.Add(new GitCheck { RepoId = repo.Id, Sha = c.Sha, Name = Cut(c.Name, 200), Status = c.Status });
            }
            else
            {
                row.Status = c.Status;
            }
        }

        await db.SaveChangesAsync(ct);
        foreach (var ticketId in touched)
        {
            await AutomateAsync(ticketId, now, ct);
        }

        await db.SaveChangesAsync(ct);
        return touched;
    }

    /// <summary>
    /// FR-15.4 for one ticket, from all its PRs and branches. Moves only forward (by board position, never out of Done) through
    /// "In progress" → "In review" → "Ready for QA", as the GitHub actor, in History. Also stamps PR opened / merged times (FR-15.5).
    /// </summary>
    /// <param name="ticketId">The ticket.</param>
    /// <param name="now">Current instant.</param>
    /// <param name="ct">Cancels the work.</param>
    private async Task AutomateAsync(Guid ticketId, DateTimeOffset now, CancellationToken ct)
    {
        var t = await db.Tickets.FirstAsync(x => x.Id == ticketId, ct);
        var prIds = db.GitLinks.Where(l => l.TicketId == ticketId && l.Kind == "pr").Select(l => l.ItemId);
        var prs = await db.GitPullRequests.Where(p => prIds.Contains(p.Id)).ToListAsync(ct);
        var opened = prs.Where(p => !p.Draft || p.MergedAt != null).ToList();
        if (opened.Count > 0)
        {
            t.PrOpenedAt ??= opened.Min(p => p.OpenedAt);
        }

        // "Merged": every PR is merged or closed, and at least one is merged.
        var merged = prs.Count > 0 && prs.All(p => p.MergedAt != null || p.State == "closed") && prs.Any(p => p.MergedAt != null);
        if (merged)
        {
            t.PrMergedAt ??= prs.Max(p => p.MergedAt);
        }

        var rules = await db.GitAutomations.FirstOrDefaultAsync(a => a.ProjectId == t.ProjectId, ct);
        if (rules is null)
        {
            return;
        }

        var statuses = await projects.GetStatusesAsync(t.ProjectId, ct);
        var target = rules.PrMerged && merged ? statuses.FirstOrDefault(s => QaStates.IsReadyForQa(s.Name))
            : rules.PrOpened && opened.Any(p => p.State == "open") ? statuses.FirstOrDefault(s => QaStates.IsInReview(s.Name))
            : rules.BranchCreated && await db.GitLinks.AnyAsync(l => l.TicketId == ticketId && l.Kind == "branch", ct) ? QaStates.BackToWork(statuses)
            : null;
        var current = statuses.FirstOrDefault(s => s.Id == t.StatusId);
        if (target is null || current is null || current.Category == StatusCategory.Done || target.Position <= current.Position)
        {
            return; // nothing to do, or it would move backwards
        }

        t.StatusId = target.Id;
        t.UpdatedAt = now;
        db.Outbox.Add(new TicketChanged(t.Id, Actor, now, [new FieldChange("Status", current.Name, target.Name)]));
        var watchers = await db.Watchers.Where(w => w.TicketId == ticketId).Select(w => w.UserId).ToListAsync(ct);
        var recipients = watchers.Append(t.AssigneeUserId ?? Guid.Empty).Where(u => u != Guid.Empty).Distinct().ToList();
        if (recipients.Count > 0 && await projects.GetKeyAsync(t.ProjectId, ct) is { } key)
        {
            db.Outbox.Add(new TicketStatusChanged(t.Id, $"{key}-{t.Number}", t.Title, current.Name, target.Name, recipients, Actor, now));
        }
    }

    /// <summary>Links an item to the tickets of the found keys (existing tickets of linked projects only). Returns those tickets.</summary>
    private async Task<List<Ticket>> LinkAsync(Guid itemId, string kind, IReadOnlyList<(string Key, int Number)> found, Dictionary<string, Guid> keys, HashSet<Guid> touched, CancellationToken ct)
    {
        var tickets = new List<Ticket>();
        foreach (var (key, number) in found)
        {
            var projectId = keys[key];
            if (await db.Tickets.FirstOrDefaultAsync(t => t.ProjectId == projectId && t.Number == number, ct) is not { } t)
            {
                continue; // looks like a key, but no such ticket
            }

            if (!await db.GitLinks.AnyAsync(l => l.TicketId == t.Id && l.Kind == kind && l.ItemId == itemId, ct)
                && !db.GitLinks.Local.Any(l => l.TicketId == t.Id && l.Kind == kind && l.ItemId == itemId))
            {
                db.GitLinks.Add(new GitLink { TicketId = t.Id, Kind = kind, ItemId = itemId });
            }

            touched.Add(t.Id);
            tickets.Add(t);
        }

        return tickets;
    }

    /// <summary>Uninstall (all repos of the installation) or repos removed from it: their rows, links and Git data go.</summary>
    private async Task RemoveAsync(GitEvent e, CancellationToken ct)
    {
        var repos = db.GitRepos.Where(r => r.InstallationId == e.InstallationId && (e.Uninstalled || e.RemovedRepos!.Contains(r.ExternalId)));
        var ids = await repos.Select(r => r.Id).ToListAsync(ct);
        var items = db.GitBranches.Where(x => ids.Contains(x.RepoId)).Select(x => x.Id)
            .Concat(db.GitCommits.Where(x => ids.Contains(x.RepoId)).Select(x => x.Id))
            .Concat(db.GitPullRequests.Where(x => ids.Contains(x.RepoId)).Select(x => x.Id));
        await db.GitLinks.Where(l => items.Contains(l.ItemId)).ExecuteDeleteAsync(ct);
        await db.GitBranches.Where(x => ids.Contains(x.RepoId)).ExecuteDeleteAsync(ct);
        await db.GitCommits.Where(x => ids.Contains(x.RepoId)).ExecuteDeleteAsync(ct);
        await db.GitPullRequests.Where(x => ids.Contains(x.RepoId)).ExecuteDeleteAsync(ct);
        await db.GitChecks.Where(x => ids.Contains(x.RepoId)).ExecuteDeleteAsync(ct);
        await db.GitRepoLinks.Where(l => ids.Contains(l.RepoId)).ExecuteDeleteAsync(ct);
        await repos.ExecuteDeleteAsync(ct);
        if (e.Uninstalled)
        {
            await db.GitInstallations.Where(i => i.InstallationId == e.InstallationId).ExecuteDeleteAsync(ct);
        }
    }

    private static string Cut(string s, int max) => s.Length > max ? s[..max] : s;
}
