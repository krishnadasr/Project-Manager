using System.Security.Cryptography;
using System.Text;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Orgs.Domain;
using Orgs.Infrastructure;
using Platform;

namespace Orgs.Application;

internal sealed class OrgsService(OrgsDbContext db, TenantContext tenant, IEmailSender email, IConfiguration config) : IOrgsApi
{
    /// <summary>Creates a Free org with the user as Owner.</summary>
    /// <param name="userId">The new user's id.</param>
    /// <param name="name">Their display name.</param>
    /// <param name="emailAddress">Their email address.</param>
    /// <param name="orgName">Name for the new org.</param>
    /// <param name="ct">Cancels the request.</param>
    public async Task<Guid> CreateOrgWithOwnerAsync(Guid userId, string name, string emailAddress, string orgName, CancellationToken ct = default)
    {
        var org = new Org { Name = orgName.Trim() };
        using var asOrg = tenant.Use(org.Id);
        db.Orgs.Add(org);
        db.Members.Add(new OrgMember { UserId = userId, Name = name, Email = Normalize(emailAddress), Role = OrgRole.Owner });
        db.Outbox.Add(new MemberJoined(org.Id, userId, name, Normalize(emailAddress)));
        await db.SaveChangesAsync(ct);
        return org.Id;
    }

    /// <summary>The preferred org if the user still belongs to it, else their first.</summary>
    /// <param name="userId">The user signing in.</param>
    /// <param name="preferredOrgId">The org they used last.</param>
    /// <param name="ct">Cancels the request.</param>
    public async Task<Guid?> GetDefaultOrgIdAsync(Guid userId, Guid? preferredOrgId, CancellationToken ct = default)
    {
        // System lookup: a user's memberships across orgs, before any org is chosen.
        var orgIds = await db.Members.IgnoreQueryFilters()
            .Where(m => m.UserId == userId)
            .OrderBy(m => m.JoinedAt)
            .Select(m => m.OrgId)
            .ToListAsync(ct);
        return preferredOrgId is { } p && orgIds.Contains(p) ? p : orgIds.Count > 0 ? orgIds[0] : null;
    }

    /// <summary>Name of the current org.</summary>
    /// <param name="ct">Cancels the request.</param>
    public Task<bool> IsSoleOwnerAsync(Guid userId, CancellationToken ct = default)
    {
        // Across every org the user is in (by user id, not the current tenant).
        var members = db.Members.IgnoreQueryFilters();
        return members.Where(m => m.UserId == userId && m.Role == OrgRole.Owner)
            .AnyAsync(mine => members.Count(o => o.OrgId == mine.OrgId && o.Role == OrgRole.Owner) == 1, ct);
    }

    public Task<string?> GetOrgNameAsync(CancellationToken ct = default) =>
        db.Orgs.Where(o => o.Id == tenant.OrgId).Select(o => o.Name).FirstOrDefaultAsync(ct);

    /// <summary>Plan of the current org.</summary>
    /// <param name="ct">Cancels the request.</param>
    public async Task<string> GetPlanAsync(CancellationToken ct = default) =>
        await db.Orgs.Where(o => o.Id == tenant.OrgId).Select(o => o.Plan).FirstOrDefaultAsync(ct) ?? Plans.Free;

    /// <summary>One member of the current org, or null.</summary>
    /// <param name="userId">The member's user id.</param>
    /// <param name="ct">Cancels the request.</param>
    public async Task<MemberInfo?> GetMemberAsync(Guid userId, CancellationToken ct = default) =>
        (await db.Members.Where(m => m.UserId == userId).ToListAsync(ct)).Select(ToInfo).FirstOrDefault();

    /// <summary>Every member of the current org.</summary>
    /// <param name="ct">Cancels the request.</param>
    public async Task<IReadOnlyList<MemberInfo>> GetMembersAsync(CancellationToken ct = default) =>
        (await db.Members.OrderBy(m => m.Name).ToListAsync(ct)).Select(ToInfo).ToList();

    /// <summary>Creates (or refreshes) an invite and emails the link, unless the plan is full or they already belong.</summary>
    /// <param name="emailAddress">Address to invite.</param>
    /// <param name="role">Org role they get on joining.</param>
    /// <param name="inviterName">Shown in the email.</param>
    /// <param name="ct">Cancels the request.</param>
    public async Task<InviteOutcome> InviteAsync(string emailAddress, OrgRole role, string inviterName, CancellationToken ct = default)
    {
        var address = Normalize(emailAddress);
        if (await db.Members.AnyAsync(m => m.Email == address, ct))
        {
            return InviteOutcome.AlreadyMember;
        }

        var now = DateTimeOffset.UtcNow;
        var existing = await db.Invites.FirstOrDefaultAsync(i => i.Email == address && i.AcceptedAt == null && i.ExpiresAt > now, ct);
        if (existing is null && await IsFullAsync(countPending: true, ct))
        {
            return InviteOutcome.LimitReached;
        }

        var token = NewToken();
        if (existing is null)
        {
            db.Invites.Add(new Invite { Email = address, Role = role, TokenHash = Hash(token), InvitedByName = inviterName });
        }
        else
        {
            existing.Role = role;
            Refresh(existing, token);
        }

        await db.SaveChangesAsync(ct);
        await SendInviteAsync(address, inviterName, token, ct);
        return InviteOutcome.Sent;
    }

    /// <summary>Issues a new token for a pending invite and emails it again.</summary>
    /// <param name="emailAddress">The invited address.</param>
    /// <param name="ct">Cancels the request.</param>
    public async Task<bool> ResendInviteAsync(string emailAddress, CancellationToken ct = default)
    {
        var address = Normalize(emailAddress);
        var invite = await db.Invites.Where(i => i.Email == address && i.AcceptedAt == null)
            .OrderByDescending(i => i.CreatedAt).FirstOrDefaultAsync(ct);
        if (invite is null)
        {
            return false;
        }

        var token = NewToken();
        Refresh(invite, token);
        await db.SaveChangesAsync(ct);
        await SendInviteAsync(address, invite.InvitedByName, token, ct);
        return true;
    }

    /// <summary>The invite behind a token, or null.</summary>
    /// <param name="token">Token from the invite link.</param>
    /// <param name="ct">Cancels the request.</param>
    public async Task<InviteInfo?> GetInviteAsync(string token, CancellationToken ct = default)
    {
        var invite = await FindByTokenAsync(token, ct);
        if (invite is null)
        {
            return null;
        }

        var orgName = await db.Orgs.Where(o => o.Id == invite.OrgId).Select(o => o.Name).FirstAsync(ct);
        return new InviteInfo(invite.Id, invite.OrgId, orgName, invite.Email, invite.Role, invite.InvitedByName, invite.IsPending(DateTimeOffset.UtcNow));
    }

    /// <summary>Joins the invite's org (re-checking the plan limit) and marks the invite used.</summary>
    /// <param name="token">Token from the invite link.</param>
    /// <param name="userId">The user accepting.</param>
    /// <param name="name">Their display name in the org.</param>
    /// <param name="ct">Cancels the request.</param>
    public async Task<(AcceptOutcome Outcome, Guid OrgId)> AcceptInviteAsync(string token, Guid userId, string name, CancellationToken ct = default)
    {
        var invite = await FindByTokenAsync(token, ct);
        if (invite is null || !invite.IsPending(DateTimeOffset.UtcNow))
        {
            return (AcceptOutcome.Invalid, Guid.Empty);
        }

        using var asOrg = tenant.Use(invite.OrgId);
        db.Attach(invite); // loaded without a tenant; track it again under the org
        if (!await db.Members.AnyAsync(m => m.UserId == userId, ct))
        {
            if (await IsFullAsync(countPending: false, ct))
            {
                return (AcceptOutcome.LimitReached, invite.OrgId);
            }

            db.Members.Add(new OrgMember { UserId = userId, Name = name, Email = invite.Email, Role = invite.Role });
            db.Outbox.Add(new MemberJoined(invite.OrgId, userId, name, invite.Email));
        }

        invite.AcceptedAt = DateTimeOffset.UtcNow;
        await db.SaveChangesAsync(ct);
        return (AcceptOutcome.Joined, invite.OrgId);
    }

    /// <summary>True when the org has reached its plan's user limit.</summary>
    /// <param name="countPending">Also count open invites (true when inviting, false when accepting).</param>
    /// <param name="ct">Cancels the request.</param>
    private async Task<bool> IsFullAsync(bool countPending, CancellationToken ct)
    {
        var plan = await db.Orgs.Where(o => o.Id == tenant.OrgId).Select(o => o.Plan).FirstAsync(ct);
        if (Plans.MaxUsers(plan) is not { } max)
        {
            return false;
        }

        var now = DateTimeOffset.UtcNow;
        var used = await db.Members.CountAsync(ct)
            + (countPending ? await db.Invites.CountAsync(i => i.AcceptedAt == null && i.ExpiresAt > now, ct) : 0);
        return used >= max;
    }

    /// <summary>Finds an invite by the hash of its token, across orgs.</summary>
    /// <param name="token">Token from the invite link.</param>
    /// <param name="ct">Cancels the request.</param>
    private Task<Invite?> FindByTokenAsync(string token, CancellationToken ct)
    {
        var hash = Hash(token);
        // System lookup: the token itself is the proof; there is no tenant yet.
        return db.Invites.IgnoreQueryFilters().AsNoTracking().FirstOrDefaultAsync(i => i.TokenHash == hash, ct);
    }

    /// <summary>Emails the invite link.</summary>
    /// <param name="address">Recipient.</param>
    /// <param name="inviterName">Who invited them.</param>
    /// <param name="token">Raw token for the link (only its hash is stored).</param>
    /// <param name="ct">Cancels the request.</param>
    private async Task SendInviteAsync(string address, string inviterName, string token, CancellationToken ct)
    {
        var orgName = await GetOrgNameAsync(ct);
        var link = $"{AppUrls.Base(config)}/app/accept-invite?token={Uri.EscapeDataString(token)}";
        await email.SendAsync(address, $"{inviterName} invited you to {orgName} on {Brand.Name}",
            $"{inviterName} invited you to join {orgName}.\n\nAccept: {link}\n\nThe link works for 7 days.", EmailPriority.Critical, ct);
    }

    /// <summary>Gives an invite a new token hash and a fresh 7-day expiry.</summary>
    /// <param name="invite">The invite to refresh.</param>
    /// <param name="token">The new raw token.</param>
    private static void Refresh(Invite invite, string token)
    {
        invite.TokenHash = Hash(token);
        invite.CreatedAt = DateTimeOffset.UtcNow;
        invite.ExpiresAt = invite.CreatedAt.Add(Invite.Lifetime);
    }

    /// <summary>Member row to its public shape.</summary>
    /// <param name="m">The member row.</param>
    private static MemberInfo ToInfo(OrgMember m) => new(m.UserId, m.Name, m.Email, m.Role, m.ReportsToUserId, m.JoinedAt);

    /// <summary>Email in stored form: trimmed, lower case.</summary>
    /// <param name="address">Email address as typed.</param>
    internal static string Normalize(string address) => address.Trim().ToLowerInvariant();

    /// <summary>A random, URL-safe 256-bit token.</summary>
    private static string NewToken() => Base64Url(RandomNumberGenerator.GetBytes(32));

    /// <summary>SHA-256 of a token, hex; what the DB stores.</summary>
    /// <param name="token">The raw token.</param>
    private static string Hash(string token) => Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(token)));

    /// <summary>Base64 without padding, safe in URLs.</summary>
    /// <param name="bytes">Bytes to encode.</param>
    private static string Base64Url(byte[] bytes) => Convert.ToBase64String(bytes).TrimEnd('=').Replace('+', '-').Replace('/', '_');
}
