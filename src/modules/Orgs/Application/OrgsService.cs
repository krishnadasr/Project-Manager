using System.Security.Cryptography;
using System.Text;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Orgs.Domain;
using Orgs.Infrastructure;
using Platform;

namespace Orgs.Application;

internal sealed class OrgsService(OrgsDbContext db, TenantContext tenant, IEmailSender email, IConfiguration config, IAuditLog audit) : IOrgsApi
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
        await RecordActivationAsync(Activation.SignupCompleted, ct);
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
            .Where(m => m.UserId == userId && m.DeactivatedAt == null)
            .OrderBy(m => m.JoinedAt)
            .Select(m => m.OrgId)
            .ToListAsync(ct);
        return preferredOrgId is { } p && orgIds.Contains(p) ? p : orgIds.Count > 0 ? orgIds[0] : null;
    }

    /// <inheritdoc />
    public Task<bool> IsSoleOwnerAsync(Guid userId, CancellationToken ct = default)
    {
        // Across every org the user is in (by user id, not the current tenant).
        var members = db.Members.IgnoreQueryFilters();
        return members.Where(m => m.UserId == userId && m.Role == OrgRole.Owner)
            .AnyAsync(mine => members.Count(o => o.OrgId == mine.OrgId && o.Role == OrgRole.Owner && o.DeactivatedAt == null && o.UserId != userId) == 0, ct);
    }

    /// <inheritdoc />
    public async Task<bool> IsDeactivatedAsync(Guid userId, CancellationToken ct = default)
    {
        var mine = await db.Members.IgnoreQueryFilters().Where(m => m.UserId == userId).Select(m => m.DeactivatedAt).ToListAsync(ct);
        return mine.Count > 0 && mine.All(d => d is not null);
    }

    /// <inheritdoc />
    public async Task<OrgCalendar> GetCalendarAsync(CancellationToken ct = default)
    {
        var o = await db.Orgs.AsNoTracking().FirstAsync(x => x.Id == tenant.OrgId, ct);
        return new OrgCalendar(o.TimeZone, o.WorkingDays, o.Holidays);
    }

    /// <inheritdoc />
    public async Task<IReadOnlySet<Guid>?> GetTeamAsync(Guid teamId, CancellationToken ct = default) =>
        await db.Teams.AnyAsync(t => t.Id == teamId && t.ArchivedAt == null, ct)
            ? (await db.TeamMembers.Where(m => m.TeamId == teamId && db.Members.Any(o => o.UserId == m.UserId && o.DeactivatedAt == null)).Select(m => m.UserId).ToListAsync(ct)).ToHashSet()
            : null;

    /// <inheritdoc />
    public async Task<IReadOnlyList<TeamInfo>> GetTeamsAsync(CancellationToken ct = default)
    {
        var teams = await db.Teams.Where(t => t.ArchivedAt == null).OrderBy(t => t.Name).Select(t => new { t.Id, t.Name }).ToListAsync(ct);
        var people = (await db.TeamMembers.Where(m => db.Members.Any(o => o.UserId == m.UserId && o.DeactivatedAt == null)).Select(m => new { m.TeamId, m.UserId }).ToListAsync(ct))
            .ToLookup(m => m.TeamId, m => m.UserId);
        return [.. teams.Select(t => new TeamInfo(t.Id, t.Name, people[t.Id].ToHashSet()))];
    }

    /// <inheritdoc />
    public async Task<IReadOnlyList<Leave>> GetLeaveAsync(DateOnly from, DateOnly to, CancellationToken ct = default) =>
        await db.TimeOff.Where(t => t.StartDate <= to && t.EndDate >= from).Select(t => new Leave(t.UserId, t.StartDate, t.EndDate, t.HalfDay)).ToListAsync(ct);

    /// <inheritdoc />
    public async Task UpdateProfileAsync(Guid userId, string name, string? title, IReadOnlyList<string> skills, decimal weeklyHours, CancellationToken ct = default)
    {
        var m = await db.Members.FirstAsync(x => x.UserId == userId, ct);
        if (m.Name != name)
        {
            m.Name = name;
            db.Outbox.Add(new MemberRenamed(userId, name));
        }

        (m.Title, m.Skills, m.WeeklyHours) = (title, [.. skills], weeklyHours);
        await db.SaveChangesAsync(ct);
    }

    /// <inheritdoc />
    public async Task<DeactivateOutcome> DeactivateAsync(Guid userId, Guid by, CancellationToken ct = default)
    {
        // Owner rows are locked, so two Owners deactivating each other at the same moment can't leave the org without one.
        await using var tx = await db.Database.BeginTransactionAsync(ct);
        await db.Database.ExecuteSqlAsync($"SELECT 1 FROM orgs.members WHERE org_id = {tenant.OrgId} AND role = 'Owner' FOR UPDATE", ct);
        var member = await db.Members.FirstOrDefaultAsync(m => m.UserId == userId, ct);
        if (member is null)
        {
            return DeactivateOutcome.NotFound;
        }

        if (userId == by)
        {
            return DeactivateOutcome.Self;
        }

        if (member.Role == OrgRole.Owner && !await db.Members.AnyAsync(m => m.UserId == by && m.Role == OrgRole.Owner && m.DeactivatedAt == null, ct))
        {
            return DeactivateOutcome.Forbidden;
        }

        if (member.DeactivatedAt is not null)
        {
            return DeactivateOutcome.Done;
        }

        if (member.Role == OrgRole.Owner && await db.Members.CountAsync(m => m.Role == OrgRole.Owner && m.DeactivatedAt == null, ct) == 1)
        {
            return DeactivateOutcome.LastOwner;
        }

        member.DeactivatedAt = DateTimeOffset.UtcNow;
        await db.Teams.Where(t => t.LeadUserId == userId).ExecuteUpdateAsync(s => s.SetProperty(t => t.LeadUserId, (Guid?)null), ct);
        await audit.WriteAsync(AuditActions.Deactivated, targetUserId: userId, ct: ct);
        await tx.CommitAsync(ct);
        return DeactivateOutcome.Done;
    }

    /// <inheritdoc />
    public Task RecordActivationAsync(string name, CancellationToken ct = default)
    {
        var (key, now) = (Activation.OrgKey(db.CurrentOrgId), DateTimeOffset.UtcNow);
        return db.Database.ExecuteSqlAsync($"INSERT INTO orgs.activation_events (org_key, name, at) VALUES ({key}, {name}, {now}) ON CONFLICT DO NOTHING", ct);
    }

    /// <inheritdoc />
    public async Task<OrgTheme?> GetThemeAsync(CancellationToken ct = default)
    {
        var org = db.CurrentOrgId;
        return await db.Orgs.Where(o => o.Id == org).Select(o => o.Theme).FirstOrDefaultAsync(ct);
    }

    /// <inheritdoc />
    public async Task<SetupState> GetSetupAsync(CancellationToken ct = default)
    {
        var (org, key) = (db.CurrentOrgId, Activation.OrgKey(db.CurrentOrgId));
        return new SetupState(
            await db.Orgs.AnyAsync(o => o.Id == org && o.SetupClosedAt == null, ct),
            await db.Activation.Where(a => a.OrgKey == key).Select(a => a.Name).ToListAsync(ct));
    }

    /// <inheritdoc />
    public async Task<IReadOnlyList<FunnelStep>> GetFunnelAsync(DateTimeOffset since, CancellationToken ct = default)
    {
        // Orgs from before the events existed have no sign-up event, so they never bend the funnel.
        var cohort = db.Activation.Where(a => a.Name == Activation.SignupCompleted && a.At >= since).Select(a => a.OrgKey);
        var counts = await db.Activation.Where(a => cohort.Contains(a.OrgKey)).GroupBy(a => a.Name).Select(g => new { g.Key, Count = g.Count() }).ToDictionaryAsync(x => x.Key, x => x.Count, ct);
        return [.. Activation.All.Select(n => new FunnelStep(n, counts.GetValueOrDefault(n)))];
    }

    /// <inheritdoc />
    public async Task<bool?> ReactivateAsync(Guid userId, CancellationToken ct = default)
    {
        var member = await db.Members.FirstOrDefaultAsync(m => m.UserId == userId, ct);
        if (member?.DeactivatedAt is null)
        {
            return member is null ? null : true;
        }

        if (await IsFullAsync(countPending: true, ct))
        {
            return false;
        }

        member.DeactivatedAt = null;
        await audit.WriteAsync(AuditActions.Reactivated, targetUserId: userId, ct: ct);
        return true;
    }

    public Task<string?> GetOrgNameAsync(CancellationToken ct = default) =>
        db.Orgs.Where(o => o.Id == tenant.OrgId).Select(o => o.Name).FirstOrDefaultAsync(ct);

    /// <inheritdoc />
    public Task<bool> HasLogoAsync(CancellationToken ct = default) => db.Logos.AnyAsync(ct);

    /// <summary>Plan of the current org.</summary>
    /// <param name="ct">Cancels the request.</param>
    public async Task<string> GetPlanAsync(CancellationToken ct = default) =>
        await db.Orgs.Where(o => o.Id == tenant.OrgId).Select(o => o.Plan).FirstOrDefaultAsync(ct) ?? Plans.Free;

    /// <summary>One active member of the current org, or null.</summary>
    /// <param name="userId">The member's user id.</param>
    /// <param name="ct">Cancels the request.</param>
    public async Task<MemberInfo?> GetMemberAsync(Guid userId, CancellationToken ct = default) =>
        (await db.Members.Where(m => m.UserId == userId && m.DeactivatedAt == null).ToListAsync(ct)).Select(ToInfo).FirstOrDefault();

    /// <inheritdoc />
    public async Task<IReadOnlyList<MemberInfo>> GetMembersAsync(CancellationToken ct = default, bool deactivated = false) =>
        (await db.Members.Where(m => deactivated || m.DeactivatedAt == null).OrderBy(m => m.Name).ToListAsync(ct)).Select(ToInfo).ToList();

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

        await audit.WriteAsync(AuditActions.Invited, address, role.ToString(), ct: ct);
        await SendInviteAsync(address, inviterName, token, ct);
        await RecordActivationAsync(Activation.InviteSent, ct);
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
        var existing = await db.Members.FirstOrDefaultAsync(m => m.UserId == userId, ct);
        if (existing?.DeactivatedAt is not null)
        {
            return (AcceptOutcome.Invalid, Guid.Empty); // an old invite must not undo a deactivation
        }

        if (existing is null)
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
        await RecordActivationAsync(Activation.FirstTeammateJoined, ct);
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
        var used = await db.Members.CountAsync(m => m.DeactivatedAt == null, ct)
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
    private static MemberInfo ToInfo(OrgMember m) =>
        new(m.UserId, People.NameOf(m), m.Email, m.Role, m.ReportsToUserId, m.JoinedAt, m.Title, m.Skills, m.WeeklyHours, m.DeactivatedAt is null);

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
