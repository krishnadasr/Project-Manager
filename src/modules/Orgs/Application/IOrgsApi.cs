using Platform;

namespace Orgs.Application;

public sealed record MemberInfo(Guid UserId, string Name, string Email, OrgRole Role, Guid? ReportsToUserId, DateTimeOffset JoinedAt);

public sealed record InviteInfo(Guid InviteId, Guid OrgId, string OrgName, string Email, OrgRole Role, string InvitedBy, bool IsPending);

public enum InviteOutcome
{
    Sent,
    LimitReached,
    AlreadyMember,
}

public enum AcceptOutcome
{
    Joined,
    Invalid,
    LimitReached,
}

/// <summary>Public face of the Orgs module. Other modules use only this (no cross-module joins).</summary>
public interface IOrgsApi
{
    /// <summary>Sign-up: new org on the Free plan with the user as Owner. Runs without a tenant.</summary>
    Task<Guid> CreateOrgWithOwnerAsync(Guid userId, string name, string email, string orgName, CancellationToken ct = default);

    /// <summary><paramref name="preferredOrgId"/> if the user is still a member there, else their first org. System lookup across orgs.</summary>
    Task<Guid?> GetDefaultOrgIdAsync(Guid userId, Guid? preferredOrgId, CancellationToken ct = default);

    Task<string?> GetOrgNameAsync(CancellationToken ct = default);

    /// <summary>A member of the current org.</summary>
    Task<MemberInfo?> GetMemberAsync(Guid userId, CancellationToken ct = default);

    Task<IReadOnlyList<MemberInfo>> GetMembersAsync(CancellationToken ct = default);

    /// <summary>Invite to the current org (checks the plan's user limit) and email the link.</summary>
    Task<InviteOutcome> InviteAsync(string email, OrgRole role, string inviterName, CancellationToken ct = default);

    /// <summary>New token and expiry for a pending invite to this email. False if there is none.</summary>
    Task<bool> ResendInviteAsync(string email, CancellationToken ct = default);

    /// <summary>Looks up an invite by its token. Runs without a tenant.</summary>
    Task<InviteInfo?> GetInviteAsync(string token, CancellationToken ct = default);

    /// <summary>Adds the user to the invite's org. Runs without a tenant.</summary>
    Task<(AcceptOutcome Outcome, Guid OrgId)> AcceptInviteAsync(string token, Guid userId, string name, CancellationToken ct = default);
}
