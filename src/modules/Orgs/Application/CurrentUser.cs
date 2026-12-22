using System.Security.Claims;
using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;
using Orgs.Domain;
using Orgs.Infrastructure;
using Platform;

namespace Orgs.Application;

/// <summary>Claims say who the user is; the org role is read from the database once per request (removed members lose access at once).</summary>
internal sealed class CurrentUser(IHttpContextAccessor http, ITenantContext tenant, OrgsDbContext db) : ICurrentUser, ISessionState
{
    /// <summary>Role loaded for this request.</summary>
    private OrgRole? _role;
    /// <summary>Session state loaded for this request.</summary>
    private SessionState? _session;
    /// <summary>True once the member was looked up (it may be missing).</summary>
    private bool _loaded;

    /// <summary>The request's user.</summary>
    private ClaimsPrincipal? Principal => http.HttpContext?.User;

    /// <summary>True when signed in with a valid user id.</summary>
    public bool IsAuthenticated => Principal?.Identity?.IsAuthenticated == true && UserId != Guid.Empty;

    /// <summary>User id from the cookie.</summary>
    public Guid UserId => Principal?.UserId() ?? Guid.Empty;

    /// <summary>Current org from the tenant.</summary>
    public Guid OrgId => tenant.OrgId;

    /// <summary>Display name from the cookie.</summary>
    public string Name => Principal?.FindFirstValue("name") ?? Principal?.Identity?.Name ?? "";

    /// <summary>The user's role in the current org, read from the DB once per request (null if not a member, or deactivated).</summary>
    /// <param name="ct">Cancels the lookup.</param>
    public async Task<OrgRole?> GetOrgRoleAsync(CancellationToken ct = default)
    {
        await LoadAsync(ct);
        return _role;
    }

    /// <inheritdoc />
    public async Task<SessionState?> GetSessionAsync(CancellationToken ct = default)
    {
        await LoadAsync(ct);
        return _session;
    }

    /// <summary>Reads the member and the org's two-factor rule once per request.</summary>
    private async Task LoadAsync(CancellationToken ct)
    {
        if (!_loaded && IsAuthenticated && OrgId != Guid.Empty)
        {
            var (userId, orgId) = (UserId, OrgId);
            var m = await db.Members.Where(x => x.UserId == userId)
                .Select(x => new { x.Role, x.DeactivatedAt, x.JoinedAt, RequiredAt = db.Orgs.Where(o => o.Id == orgId).Select(o => o.TwoFactorRequiredAt).FirstOrDefault() })
                .FirstOrDefaultAsync(ct);
            if (m is not null)
            {
                _role = m.DeactivatedAt is null ? m.Role : null;
                // New people get the same week, counted from the day they joined.
                var from = m.RequiredAt is { } r ? (r > m.JoinedAt ? r : m.JoinedAt) : (DateTimeOffset?)null;
                _session = new SessionState(m.DeactivatedAt is not null, from?.AddDays(Org.TwoFactorGraceDays));
            }
        }

        _loaded = true;
    }
}
