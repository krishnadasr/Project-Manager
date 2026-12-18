using System.Security.Claims;
using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;
using Orgs.Infrastructure;
using Platform;

namespace Orgs.Application;

/// <summary>Claims say who the user is; the org role is read from the database once per request (removed members lose access at once).</summary>
internal sealed class CurrentUser(IHttpContextAccessor http, ITenantContext tenant, OrgsDbContext db) : ICurrentUser
{
    /// <summary>Role loaded for this request.</summary>
    private OrgRole? _role;
    /// <summary>True once the role was looked up (it may be null).</summary>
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

    /// <summary>The user's role in the current org, read from the DB once per request (null if not a member).</summary>
    /// <param name="ct">Cancels the lookup.</param>
    public async Task<OrgRole?> GetOrgRoleAsync(CancellationToken ct = default)
    {
        if (!_loaded && IsAuthenticated && OrgId != Guid.Empty)
        {
            var userId = UserId;
            _role = await db.Members.Where(m => m.UserId == userId).Select(m => (OrgRole?)m.Role).FirstOrDefaultAsync(ct);
        }

        _loaded = true;
        return _role;
    }
}
