using Platform;

namespace Orgs.Application;

/// <summary>An org member as other modules see it.</summary>
/// <param name="UserId">The user's id.</param>
/// <param name="Name">Display name.</param>
/// <param name="Email">Email address.</param>
/// <param name="Role">Org role.</param>
/// <param name="ReportsToUserId">Their manager, if set.</param>
/// <param name="JoinedAt">When they joined.</param>
public sealed record MemberInfo(Guid UserId, string Name, string Email, OrgRole Role, Guid? ReportsToUserId, DateTimeOffset JoinedAt);

/// <summary>An invite as the accept page sees it.</summary>
/// <param name="InviteId">The invite.</param>
/// <param name="OrgId">The org.</param>
/// <param name="OrgName">Org name.</param>
/// <param name="Email">Email address.</param>
/// <param name="Role">Org role.</param>
/// <param name="InvitedBy">Who invited them.</param>
/// <param name="IsPending">Still unused and not expired.</param>
public sealed record InviteInfo(Guid InviteId, Guid OrgId, string OrgName, string Email, OrgRole Role, string InvitedBy, bool IsPending);

public enum InviteOutcome
{
    /// <summary>Invite created and emailed.</summary>
    Sent,
    /// <summary>The plan's user limit is reached.</summary>
    LimitReached,
    /// <summary>That email is already in the org.</summary>
    AlreadyMember,
}

public enum AcceptOutcome
{
    /// <summary>The user joined the org.</summary>
    Joined,
    /// <summary>Unknown, used or expired invite.</summary>
    Invalid,
    /// <summary>The plan's user limit is reached.</summary>
    LimitReached,
}

/// <summary>Public face of the Orgs module. Other modules use only this (no cross-module joins).</summary>
public interface IOrgsApi
{
    /// <summary>Sign-up: new org on the Free plan with the user as Owner. Runs without a tenant.</summary>
    /// <param name="userId">The new user's id.</param>
    /// <param name="name">Their display name.</param>
    /// <param name="email">Their email address.</param>
    /// <param name="orgName">Name for the new org.</param>
    /// <param name="ct">Cancels the request.</param>
    Task<Guid> CreateOrgWithOwnerAsync(Guid userId, string name, string email, string orgName, CancellationToken ct = default);

    /// <summary><paramref name="preferredOrgId"/> if the user is still a member there, else their first org. System lookup across orgs.</summary>
    /// <param name="userId">The user signing in.</param>
    /// <param name="preferredOrgId">The org they used last, if any.</param>
    /// <param name="ct">Cancels the request.</param>
    Task<Guid?> GetDefaultOrgIdAsync(Guid userId, Guid? preferredOrgId, CancellationToken ct = default);

    /// <summary>True when the user is the only Owner of some org (they must hand it over before deleting their account).</summary>
    /// <param name="userId">The user.</param>
    /// <param name="ct">Cancels the request.</param>
    Task<bool> IsSoleOwnerAsync(Guid userId, CancellationToken ct = default);

    /// <summary>Name of the current org.</summary>
    /// <param name="ct">Cancels the request.</param>
    Task<string?> GetOrgNameAsync(CancellationToken ct = default);

    /// <summary>Plan of the current org (Free when the org is unknown).</summary>
    /// <param name="ct">Cancels the request.</param>
    Task<string> GetPlanAsync(CancellationToken ct = default);

    /// <summary>A member of the current org, or null.</summary>
    /// <param name="userId">The member's user id.</param>
    /// <param name="ct">Cancels the request.</param>
    Task<MemberInfo?> GetMemberAsync(Guid userId, CancellationToken ct = default);

    /// <summary>Every member of the current org.</summary>
    /// <param name="ct">Cancels the request.</param>
    Task<IReadOnlyList<MemberInfo>> GetMembersAsync(CancellationToken ct = default);

    /// <summary>Invite to the current org (checks the plan's user limit) and email the link.</summary>
    /// <param name="email">Address to invite.</param>
    /// <param name="role">Org role they get on joining.</param>
    /// <param name="inviterName">Shown in the email.</param>
    /// <param name="ct">Cancels the request.</param>
    Task<InviteOutcome> InviteAsync(string email, OrgRole role, string inviterName, CancellationToken ct = default);

    /// <summary>New token and expiry for a pending invite to this email. False if there is none.</summary>
    /// <param name="email">The invited address.</param>
    /// <param name="ct">Cancels the request.</param>
    Task<bool> ResendInviteAsync(string email, CancellationToken ct = default);

    /// <summary>Looks up an invite by its token. Runs without a tenant.</summary>
    /// <param name="token">Token from the invite link.</param>
    /// <param name="ct">Cancels the request.</param>
    Task<InviteInfo?> GetInviteAsync(string token, CancellationToken ct = default);

    /// <summary>Adds the user to the invite's org. Runs without a tenant.</summary>
    /// <param name="token">Token from the invite link.</param>
    /// <param name="userId">The user accepting.</param>
    /// <param name="name">Their display name in the org.</param>
    /// <param name="ct">Cancels the request.</param>
    Task<(AcceptOutcome Outcome, Guid OrgId)> AcceptInviteAsync(string token, Guid userId, string name, CancellationToken ct = default);
}
