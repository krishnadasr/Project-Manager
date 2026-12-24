using Orgs.Domain;
using Platform;

namespace Orgs.Application;

/// <summary>An org member as other modules see it.</summary>
/// <param name="UserId">The user's id.</param>
/// <param name="Name">Display name.</param>
/// <param name="Email">Email address.</param>
/// <param name="Role">Org role.</param>
/// <param name="ReportsToUserId">Their manager, if set.</param>
/// <param name="JoinedAt">When they joined.</param>
/// <param name="Title">Job title.</param>
/// <param name="Skills">Skills.</param>
/// <param name="WeeklyHours">Weekly capacity.</param>
/// <param name="Active">False once deactivated.</param>
public sealed record MemberInfo(
    Guid UserId, string Name, string Email, OrgRole Role, Guid? ReportsToUserId, DateTimeOffset JoinedAt,
    string? Title, IReadOnlyList<string> Skills, decimal WeeklyHours, bool Active);

/// <summary>The org's default calendar.</summary>
/// <param name="TimeZone">IANA id.</param>
/// <param name="WorkingDays">Working weekdays (0 = Sunday).</param>
/// <param name="Holidays">Days off.</param>
public sealed record OrgCalendar(string TimeZone, IReadOnlyList<int> WorkingDays, IReadOnlyList<DateOnly> Holidays);

/// <summary>A team and who is in it.</summary>
/// <param name="Id">The team.</param>
/// <param name="Name">Team name.</param>
/// <param name="UserIds">Active people.</param>
public sealed record TeamInfo(Guid Id, string Name, IReadOnlySet<Guid> UserIds);

/// <summary>Leave without its reason: what planning needs, and all anyone else may know.</summary>
/// <param name="UserId">Who.</param>
/// <param name="Start">First day.</param>
/// <param name="End">Last day.</param>
/// <param name="HalfDay">Half of each day.</param>
public sealed record Leave(Guid UserId, DateOnly Start, DateOnly End, bool HalfDay);

/// <summary>Why a deactivation was refused.</summary>
public enum DeactivateOutcome
{
    /// <summary>Done (or it was done before).</summary>
    Done,
    /// <summary>No such member.</summary>
    NotFound,
    /// <summary>Only an Owner may deactivate an Owner.</summary>
    Forbidden,
    /// <summary>The org would have no active Owner left.</summary>
    LastOwner,
    /// <summary>Nobody deactivates themselves.</summary>
    Self,
}

/// <summary>What the session gate needs to know about the signed-in member (read once per request).</summary>
/// <param name="Deactivated">Their membership was deactivated.</param>
/// <param name="TwoFactorDeadline">From when they need two-factor to use the app; null = optional.</param>
public sealed record SessionState(bool Deactivated, DateTimeOffset? TwoFactorDeadline);

/// <summary>State of the current session's membership.</summary>
public interface ISessionState
{
    /// <summary>The state; null when signed out or not a member.</summary>
    /// <param name="ct">Cancels the lookup.</param>
    Task<SessionState?> GetSessionAsync(CancellationToken ct = default);
}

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

    /// <summary>True when the current org has uploaded a logo.</summary>
    /// <param name="ct">Cancels the request.</param>
    Task<bool> HasLogoAsync(CancellationToken ct = default);

    /// <summary>Plan of the current org (Free when the org is unknown).</summary>
    /// <param name="ct">Cancels the request.</param>
    Task<string> GetPlanAsync(CancellationToken ct = default);

    /// <summary>True when every membership of the user is deactivated (they may not sign in).</summary>
    /// <param name="userId">The user.</param>
    /// <param name="ct">Cancels the request.</param>
    Task<bool> IsDeactivatedAsync(Guid userId, CancellationToken ct = default);

    /// <summary>Default calendar of the current org.</summary>
    /// <param name="ct">Cancels the request.</param>
    Task<OrgCalendar> GetCalendarAsync(CancellationToken ct = default);

    /// <summary>Active members of a live team, or null when the current org has no such team.</summary>
    /// <param name="teamId">The team.</param>
    /// <param name="ct">Cancels the request.</param>
    Task<IReadOnlySet<Guid>?> GetTeamAsync(Guid teamId, CancellationToken ct = default);

    /// <summary>Every active team with its active people.</summary>
    /// <param name="ct">Cancels the query.</param>
    Task<IReadOnlyList<TeamInfo>> GetTeamsAsync(CancellationToken ct = default);

    /// <summary>Leave that touches the period.</summary>
    /// <param name="from">First day.</param>
    /// <param name="to">Last day.</param>
    /// <param name="ct">Cancels the request.</param>
    Task<IReadOnlyList<Leave>> GetLeaveAsync(DateOnly from, DateOnly to, CancellationToken ct = default);

    /// <summary>Saves the user's own profile in the current org.</summary>
    /// <param name="userId">The user.</param>
    /// <param name="name">Display name.</param>
    /// <param name="title">Job title.</param>
    /// <param name="skills">Skills.</param>
    /// <param name="weeklyHours">Weekly capacity.</param>
    /// <param name="ct">Cancels the request.</param>
    Task UpdateProfileAsync(Guid userId, string name, string? title, IReadOnlyList<string> skills, decimal weeklyHours, CancellationToken ct = default);

    /// <summary>Deactivates a member: their sessions stop with the next request, they no longer count to the plan, and they stop leading teams.</summary>
    /// <param name="userId">The member.</param>
    /// <param name="by">Who does it.</param>
    /// <param name="ct">Cancels the request.</param>
    Task<DeactivateOutcome> DeactivateAsync(Guid userId, Guid by, CancellationToken ct = default);

    /// <summary>Records an activation event once per org (see <see cref="Activation"/>).</summary>
    /// <param name="name">Event name.</param>
    /// <param name="ct">Cancels the request.</param>
    Task RecordActivationAsync(string name, CancellationToken ct = default);

    /// <summary>The current org's look; null = the built-in theme.</summary>
    /// <param name="ct">Cancels the request.</param>
    Task<OrgTheme?> GetThemeAsync(CancellationToken ct = default);

    /// <summary>Setup progress of the current org.</summary>
    /// <param name="ct">Cancels the request.</param>
    Task<SetupState> GetSetupAsync(CancellationToken ct = default);

    /// <summary>The funnel over every org that signed up since a moment. Counts only; for the platform operator.</summary>
    /// <param name="since">Start of the period.</param>
    /// <param name="ct">Cancels the request.</param>
    Task<IReadOnlyList<FunnelStep>> GetFunnelAsync(DateTimeOffset since, CancellationToken ct = default);

    /// <summary>Lets a deactivated member back in; null when there is no such member, false when the plan is full.</summary>
    /// <param name="userId">The member.</param>
    /// <param name="ct">Cancels the request.</param>
    Task<bool?> ReactivateAsync(Guid userId, CancellationToken ct = default);

    /// <summary>An active member of the current org, or null.</summary>
    /// <param name="userId">The member's user id.</param>
    /// <param name="ct">Cancels the request.</param>
    Task<MemberInfo?> GetMemberAsync(Guid userId, CancellationToken ct = default);

    /// <summary>Every active member of the current org.</summary>
    /// <param name="ct">Cancels the request.</param>
    /// <param name="deactivated">Also the deactivated ones, whose names then end in "(deactivated)".</param>
    Task<IReadOnlyList<MemberInfo>> GetMembersAsync(CancellationToken ct = default, bool deactivated = false);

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
