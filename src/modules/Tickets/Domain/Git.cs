using Platform;

namespace Tickets.Domain;

// FR-15 Git integration. GitHub first; GitLab and Azure DevOps later behind IGitProvider. No tokens are ever stored.

/// <summary>A GitHub App installation connected to an org. One installation (one GitHub account) belongs to one org only.</summary>
public sealed class GitInstallation : IOrgScoped
{
    /// <summary>Row id.</summary>
    public Guid Id { get; init; } = Guid.CreateVersion7();
    /// <summary>Org (tenant) that owns this row.</summary>
    public Guid OrgId { get; set; }
    /// <summary>"GitHub" (GitLab, AzureDevOps later).</summary>
    public string Provider { get; init; } = "GitHub";
    /// <summary>The provider's installation id (globally unique).</summary>
    public long InstallationId { get; init; }
    /// <summary>GitHub account (user or organization) it is installed on.</summary>
    public required string Account { get; set; }
    /// <summary>Who connected it.</summary>
    public Guid ConnectedBy { get; init; }
    /// <summary>When.</summary>
    public DateTimeOffset ConnectedAt { get; init; }
}

/// <summary>A repository of an installation that at least one project uses.</summary>
public sealed class GitRepo : IOrgScoped
{
    /// <summary>Row id.</summary>
    public Guid Id { get; init; } = Guid.CreateVersion7();
    /// <summary>Org (tenant) that owns this row.</summary>
    public Guid OrgId { get; set; }
    /// <summary>The provider's installation id.</summary>
    public long InstallationId { get; init; }
    /// <summary>The provider's repository id (stable across renames).</summary>
    public required string ExternalId { get; init; }
    /// <summary>"owner/name" (updated on rename).</summary>
    public required string FullName { get; set; }
    /// <summary>Web address.</summary>
    public required string Url { get; set; }
}

/// <summary>A repo used by a project (one repo can serve several projects of the same org).</summary>
public sealed class GitRepoLink : IOrgScoped
{
    /// <summary>Org (tenant) that owns this row.</summary>
    public Guid OrgId { get; set; }
    /// <summary>The repo.</summary>
    public Guid RepoId { get; init; }
    /// <summary>The project.</summary>
    public Guid ProjectId { get; init; }
}

/// <summary>Per-project automation (FR-15.4). No row = all off (projects that existed before Week 10); new projects get PR rules on.</summary>
public sealed class GitAutomation : IOrgScoped
{
    /// <summary>The project.</summary>
    public Guid ProjectId { get; init; }
    /// <summary>Org (tenant) that owns this row.</summary>
    public Guid OrgId { get; set; }
    /// <summary>PR opened (not draft) → In review.</summary>
    public bool PrOpened { get; set; }
    /// <summary>All PRs merged (or merged + closed) → Ready for QA.</summary>
    public bool PrMerged { get; set; }
    /// <summary>First branch → In progress.</summary>
    public bool BranchCreated { get; set; }
    /// <summary>Target of "PR opened" (null = default: the status named In review).</summary>
    public Guid? PrOpenedStatusId { get; set; }
    /// <summary>Target of "PR merged" (null = default: the status named Ready for QA).</summary>
    public Guid? PrMergedStatusId { get; set; }
    /// <summary>Target of "first branch" (null = default: In progress, else the first plain in-progress status).</summary>
    public Guid? BranchStatusId { get; set; }

    /// <summary>
    /// The status each rule moves to: the PM's pick while it still exists, else the default by name or category. Null = "Not set".
    /// </summary>
    /// <param name="statuses">The project's live statuses.</param>
    public (Projects.Application.StatusInfo? Opened, Projects.Application.StatusInfo? Merged, Projects.Application.StatusInfo? Branch) Targets(IReadOnlyList<Projects.Application.StatusInfo> statuses)
    {
        Projects.Application.StatusInfo? Pick(Guid? id) => id is { } x ? statuses.FirstOrDefault(s => s.Id == x) : null;
        return (Pick(PrOpenedStatusId) ?? statuses.FirstOrDefault(s => QaStates.IsInReview(s.Name)),
            Pick(PrMergedStatusId) ?? statuses.FirstOrDefault(s => QaStates.IsReadyForQa(s.Name)),
            Pick(BranchStatusId) ?? QaStates.BackToWork(statuses));
    }
}

/// <summary>A branch seen in a linked repo.</summary>
public sealed class GitBranch : IOrgScoped
{
    /// <summary>Row id.</summary>
    public Guid Id { get; init; } = Guid.CreateVersion7();
    /// <summary>Org (tenant) that owns this row.</summary>
    public Guid OrgId { get; set; }
    /// <summary>The repo.</summary>
    public Guid RepoId { get; init; }
    /// <summary>Branch name.</summary>
    public required string Name { get; init; }
    /// <summary>First seen.</summary>
    public DateTimeOffset CreatedAt { get; init; }
    /// <summary>Set when the branch is deleted.</summary>
    public DateTimeOffset? DeletedAt { get; set; }
}

/// <summary>A commit seen in a linked repo (first line of the message only).</summary>
public sealed class GitCommit : IOrgScoped
{
    /// <summary>Row id.</summary>
    public Guid Id { get; init; } = Guid.CreateVersion7();
    /// <summary>Org (tenant) that owns this row.</summary>
    public Guid OrgId { get; set; }
    /// <summary>The repo.</summary>
    public Guid RepoId { get; init; }
    /// <summary>Commit SHA.</summary>
    public required string Sha { get; init; }
    /// <summary>First line of the message.</summary>
    public required string Message { get; init; }
    /// <summary>Author name or login.</summary>
    public required string Author { get; init; }
    /// <summary>Web address.</summary>
    public required string Url { get; init; }
    /// <summary>Commit time.</summary>
    public DateTimeOffset At { get; init; }
}

/// <summary>A pull request in a linked repo.</summary>
public sealed class GitPullRequest : IOrgScoped
{
    /// <summary>Row id.</summary>
    public Guid Id { get; init; } = Guid.CreateVersion7();
    /// <summary>Org (tenant) that owns this row.</summary>
    public Guid OrgId { get; set; }
    /// <summary>The repo.</summary>
    public Guid RepoId { get; init; }
    /// <summary>PR number in the repo.</summary>
    public int Number { get; init; }
    /// <summary>Title.</summary>
    public required string Title { get; set; }
    /// <summary>"open" or "closed".</summary>
    public required string State { get; set; }
    /// <summary>Draft PR.</summary>
    public bool Draft { get; set; }
    /// <summary>When merged; null if not.</summary>
    public DateTimeOffset? MergedAt { get; set; }
    /// <summary>Author login.</summary>
    public required string Author { get; set; }
    /// <summary>Web address.</summary>
    public required string Url { get; set; }
    /// <summary>Source branch.</summary>
    public required string HeadRef { get; set; }
    /// <summary>Head commit (its checks are the build status).</summary>
    public required string HeadSha { get; set; }
    /// <summary>"approved", "changes_requested" or null.</summary>
    public string? Review { get; set; }
    /// <summary>When opened.</summary>
    public DateTimeOffset OpenedAt { get; init; }
    /// <summary>Last change seen (older events never overwrite newer data).</summary>
    public DateTimeOffset UpdatedAt { get; set; }
}

/// <summary>One CI check (check run or commit status) on a commit; build status = worst of them.</summary>
public sealed class GitCheck : IOrgScoped
{
    /// <summary>Org (tenant) that owns this row.</summary>
    public Guid OrgId { get; set; }
    /// <summary>The repo.</summary>
    public Guid RepoId { get; init; }
    /// <summary>Commit SHA.</summary>
    public required string Sha { get; init; }
    /// <summary>Check name or status context (one row per CI app/job).</summary>
    public required string Name { get; init; }
    /// <summary>"passed", "failed" or "running".</summary>
    public required string Status { get; set; }
}

/// <summary>A branch, PR or commit linked to a ticket by a key in its name, title, body or message.</summary>
public sealed class GitLink : IOrgScoped
{
    /// <summary>Org (tenant) that owns this row.</summary>
    public Guid OrgId { get; set; }
    /// <summary>The ticket.</summary>
    public Guid TicketId { get; init; }
    /// <summary>"branch", "pr" or "commit".</summary>
    public required string Kind { get; init; }
    /// <summary>Row id of the branch, PR or commit.</summary>
    public Guid ItemId { get; init; }
}

/// <summary>A received webhook delivery (platform-wide, no OrgId filter: looked up by delivery id before the org is known). Replays are dropped.</summary>
public sealed class GitDelivery
{
    /// <summary>X-GitHub-Delivery (unique per delivery).</summary>
    public required string Id { get; init; }
    /// <summary>X-GitHub-Event.</summary>
    public required string Event { get; init; }
    /// <summary>The org it belongs to; null when no connected installation matched (ignored).</summary>
    public Guid? OrgId { get; init; }
    /// <summary>Raw JSON body (cleared once processed).</summary>
    public required string Payload { get; set; }
    /// <summary>When received.</summary>
    public DateTimeOffset ReceivedAt { get; init; }
    /// <summary>When processed.</summary>
    public DateTimeOffset? ProcessedAt { get; set; }
}

/// <summary>Event: process a stored webhook delivery (answers GitHub at once; work happens in the outbox worker).</summary>
/// <param name="DeliveryId">The delivery.</param>
public sealed record GitDeliveryReceived(string DeliveryId);

/// <summary>Event: a repo was linked to a project; fetch its recent branches, PRs and checks.</summary>
/// <param name="RepoId">The repo row.</param>
public sealed record GitRepoLinked(Guid RepoId);

// Provider-neutral data: webhooks and reconciliation both produce a GitEvent, and one code path applies it.

/// <summary>A repository as the provider names it.</summary>
/// <param name="ExternalId">Provider repo id.</param>
/// <param name="FullName">"owner/name".</param>
/// <param name="Url">Web address.</param>
public sealed record GitRepoRef(string ExternalId, string FullName, string Url);

/// <summary>A branch created, seen or deleted.</summary>
public sealed record GitBranchData(string Name, bool Deleted, DateTimeOffset At);

/// <summary>A commit and the branch it was pushed to (if known).</summary>
public sealed record GitCommitData(string Sha, string Message, string Author, string Url, DateTimeOffset At, string? Branch);

/// <summary>A pull request's current state.</summary>
public sealed record GitPrData(
    int Number, string Title, string? Body, string State, bool Draft, DateTimeOffset? MergedAt, string Author, string Url,
    string HeadRef, string HeadSha, DateTimeOffset OpenedAt, DateTimeOffset UpdatedAt);

/// <summary>A review on a PR ("approved" or "changes_requested"; comments are ignored).</summary>
public sealed record GitReviewData(int PrNumber, string State);

/// <summary>A check on a commit: "passed", "failed" or "running".</summary>
public sealed record GitCheckData(string Sha, string Name, string Status);

/// <summary>Everything one delivery (or one reconciliation pass) says about one repo.</summary>
/// <param name="InstallationId">Provider installation.</param>
/// <param name="Repo">The repo; null for installation-level events.</param>
/// <param name="Branches">Branches.</param>
/// <param name="Commits">Commits.</param>
/// <param name="PullRequests">PRs.</param>
/// <param name="Reviews">Reviews.</param>
/// <param name="Checks">Checks.</param>
/// <param name="Uninstalled">The app was uninstalled or suspended.</param>
/// <param name="RemovedRepos">Repo ids taken out of the installation.</param>
public sealed record GitEvent(
    long InstallationId, GitRepoRef? Repo, IReadOnlyList<GitBranchData> Branches, IReadOnlyList<GitCommitData> Commits,
    IReadOnlyList<GitPrData> PullRequests, IReadOnlyList<GitReviewData> Reviews, IReadOnlyList<GitCheckData> Checks,
    bool Uninstalled = false, IReadOnlyList<string>? RemovedRepos = null);
