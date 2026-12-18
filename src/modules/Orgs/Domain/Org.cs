using Platform;

namespace Orgs.Domain;

/// <summary>The tenant itself (not IOrgScoped): always loaded by the current tenant's id.</summary>
public sealed class Org
{
    public Guid Id { get; init; } = Guid.CreateVersion7();
    public required string Name { get; set; }
    public string Plan { get; set; } = Plans.Free;
    public DateTimeOffset CreatedAt { get; init; } = DateTimeOffset.UtcNow;
}

public sealed class OrgMember : IOrgScoped
{
    public Guid Id { get; init; } = Guid.CreateVersion7();
    public Guid OrgId { get; set; }
    public Guid UserId { get; init; }
    public required string Name { get; set; }
    public required string Email { get; set; }
    public OrgRole Role { get; set; }
    public Guid? ReportsToUserId { get; set; }
    public DateTimeOffset JoinedAt { get; init; } = DateTimeOffset.UtcNow;
}

public sealed class Invite : IOrgScoped
{
    public static readonly TimeSpan Lifetime = TimeSpan.FromDays(7);

    public Guid Id { get; init; } = Guid.CreateVersion7();
    public Guid OrgId { get; set; }
    public required string Email { get; set; }
    public OrgRole Role { get; set; }
    public required string TokenHash { get; set; }
    public required string InvitedByName { get; set; }
    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;
    public DateTimeOffset ExpiresAt { get; set; } = DateTimeOffset.UtcNow.Add(Lifetime);
    public DateTimeOffset? AcceptedAt { get; set; }

    /// <summary>True while the invite is unused and not expired.</summary>
    /// <param name="now">The current time.</param>
    public bool IsPending(DateTimeOffset now) => AcceptedAt is null && ExpiresAt > now;
}

/// <summary>Published when someone joins an org (sign-up or invite). Projects binds pending project invites by email.</summary>
public sealed record MemberJoined(Guid OrgId, Guid UserId, string Name, string Email);
