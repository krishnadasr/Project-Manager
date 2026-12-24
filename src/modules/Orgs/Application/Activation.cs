using System.Security.Cryptography;

namespace Orgs.Application;

/// <summary>
/// Activation events (FR-13.4), first-party: each is kept once per org, under a one-way hash of the org id and with no user, name or content.
/// They drive the owner's funnel and tick off the org's own "Getting started" list.
/// </summary>
public static class Activation
{
    /// <summary>An org was created.</summary>
    public const string SignupCompleted = "signup_completed";
    /// <summary>The org was named in the setup or the settings.</summary>
    public const string OrgNamed = "org_named";
    /// <summary>First invite.</summary>
    public const string InviteSent = "invite_sent";
    /// <summary>First project that is not the sample.</summary>
    public const string FirstProjectCreated = "first_project_created";
    /// <summary>First ticket outside the sample.</summary>
    public const string FirstTicketCreated = "first_ticket_created";
    /// <summary>First invited person joined.</summary>
    public const string FirstTeammateJoined = "first_teammate_joined";
    /// <summary>The sample project was deleted.</summary>
    public const string SampleDeleted = "sample_deleted";

    /// <summary>All events, in funnel order.</summary>
    public static readonly string[] All = [SignupCompleted, OrgNamed, InviteSent, FirstProjectCreated, FirstTicketCreated, FirstTeammateJoined, SampleDeleted];

    /// <summary>What an event is stored under.</summary>
    /// <param name="orgId">The org.</param>
    public static string OrgKey(Guid orgId) => Convert.ToHexStringLower(SHA256.HashData(orgId.ToByteArray()));
}

/// <summary>One step of the funnel.</summary>
/// <param name="Name">Event name.</param>
/// <param name="Orgs">Orgs that signed up in the period and reached it.</param>
public sealed record FunnelStep(string Name, int Orgs);

/// <summary>How far the org's setup is.</summary>
/// <param name="Open">The "Getting started" card still shows.</param>
/// <param name="Events">Activation events reached.</param>
public sealed record SetupState(bool Open, IReadOnlyList<string> Events);
