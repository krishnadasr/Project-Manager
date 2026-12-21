using System.Text.Json;
using Tickets.Domain;

namespace Tickets.Application;

/// <summary>
/// One Git host (FR-15). GitHub now; GitLab and Azure DevOps later implement the same members.
/// Implementations never persist tokens: they mint short-lived ones and keep them in memory only.
/// </summary>
public interface IGitProvider
{
    /// <summary>"GitHub".</summary>
    string Name { get; }

    /// <summary>True when the app id, private key, webhook secret and app slug are configured.</summary>
    bool Configured { get; }

    /// <summary>Where the user installs the app and picks repos; <paramref name="state"/> comes back on the callback.</summary>
    /// <param name="state">Signed, short-lived state.</param>
    string InstallUrl(string state);

    /// <summary>True when the signed-in GitHub user (OAuth <paramref name="code"/> from the install callback) can access the installation.</summary>
    /// <param name="code">One-time OAuth code; its token is used once and dropped.</param>
    /// <param name="installationId">The installation from the callback.</param>
    /// <param name="ct">Cancels the calls.</param>
    Task<(bool Ok, string? Account)> VerifyInstallationAsync(string code, long installationId, CancellationToken ct);

    /// <summary>Repos the installation can see.</summary>
    /// <param name="installationId">The installation.</param>
    /// <param name="ct">Cancels the call.</param>
    Task<IReadOnlyList<GitRepoRef>> ListReposAsync(long installationId, CancellationToken ct);

    /// <summary>Recent branches, commits, PRs, reviews and checks of a repo (reconciliation fills missed webhooks).</summary>
    /// <param name="installationId">The installation.</param>
    /// <param name="repo">The repo.</param>
    /// <param name="ct">Cancels the calls.</param>
    Task<GitEvent> FetchRecentAsync(long installationId, GitRepoRef repo, CancellationToken ct);

    /// <summary>Constant-time check of the webhook signature header over the raw body.</summary>
    /// <param name="body">Raw request body.</param>
    /// <param name="signature">The signature header.</param>
    bool VerifySignature(byte[] body, string? signature);

    /// <summary>When the event happened, if the payload says (old deliveries are rejected).</summary>
    /// <param name="payload">Webhook JSON.</param>
    DateTimeOffset? EventTime(JsonElement payload);

    /// <summary>The installation id of a webhook payload, if any.</summary>
    /// <param name="payload">Webhook JSON.</param>
    long? InstallationOf(JsonElement payload);

    /// <summary>Turns a webhook into provider-neutral data; null for events we don't use.</summary>
    /// <param name="eventName">Event header.</param>
    /// <param name="payload">Webhook JSON.</param>
    GitEvent? Parse(string eventName, JsonElement payload);
}
