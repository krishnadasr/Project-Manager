using Platform;

namespace Orgs.Domain;

/// <summary>The tenant itself (not IOrgScoped): always loaded by the current tenant's id.</summary>
public sealed class Org
{
    /// <summary>Org id.</summary>
    public Guid Id { get; init; } = Guid.CreateVersion7();
    /// <summary>Org name.</summary>
    public required string Name { get; set; }
    /// <summary>Plan name (Free, Pro, Business).</summary>
    public string Plan { get; set; } = Plans.Free;
    /// <summary>When it was created.</summary>
    public DateTimeOffset CreatedAt { get; init; } = DateTimeOffset.UtcNow;
}

public sealed class OrgMember : IOrgScoped
{
    /// <summary>Membership id.</summary>
    public Guid Id { get; init; } = Guid.CreateVersion7();
    /// <summary>Org (tenant) that owns this row.</summary>
    public Guid OrgId { get; set; }
    /// <summary>The member's user id.</summary>
    public Guid UserId { get; init; }
    /// <summary>Member's display name.</summary>
    public required string Name { get; set; }
    /// <summary>Member's email.</summary>
    public required string Email { get; set; }
    /// <summary>Org role.</summary>
    public OrgRole Role { get; set; }
    /// <summary>Their manager, if set.</summary>
    public Guid? ReportsToUserId { get; set; }
    /// <summary>When they joined.</summary>
    public DateTimeOffset JoinedAt { get; init; } = DateTimeOffset.UtcNow;
}

public sealed class Invite : IOrgScoped
{
    /// <summary>How long an invite link works.</summary>
    public static readonly TimeSpan Lifetime = TimeSpan.FromDays(7);

    /// <summary>Invite id.</summary>
    public Guid Id { get; init; } = Guid.CreateVersion7();
    /// <summary>Org (tenant) that owns this row.</summary>
    public Guid OrgId { get; set; }
    /// <summary>Invited email (lower case).</summary>
    public required string Email { get; set; }
    /// <summary>Role given on joining.</summary>
    public OrgRole Role { get; set; }
    /// <summary>SHA-256 of the link token (the token itself is never stored).</summary>
    public required string TokenHash { get; set; }
    /// <summary>Who invited them.</summary>
    public required string InvitedByName { get; set; }
    /// <summary>When it was sent (or last re-sent).</summary>
    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;
    /// <summary>When the link stops working.</summary>
    public DateTimeOffset ExpiresAt { get; set; } = DateTimeOffset.UtcNow.Add(Lifetime);
    /// <summary>When it was accepted; null while open.</summary>
    public DateTimeOffset? AcceptedAt { get; set; }

    /// <summary>True while the invite is unused and not expired.</summary>
    /// <param name="now">The current time.</param>
    public bool IsPending(DateTimeOffset now) => AcceptedAt is null && ExpiresAt > now;
}

/// <summary>Published when someone joins an org (sign-up or invite). Projects binds pending project invites by email.</summary>
/// <param name="OrgId">The org.</param>
/// <param name="UserId">The user's id.</param>
/// <param name="Name">Display name.</param>
/// <param name="Email">Email address.</param>
public sealed record MemberJoined(Guid OrgId, Guid UserId, string Name, string Email);
