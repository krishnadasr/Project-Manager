using System.Security.Claims;
using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;
using Orgs.Infrastructure;
using Platform;

namespace Orgs.Application;

/// <summary>Claims say who the user is; the org role is read from the database once per request (removed members lose access at once).</summary>
internal sealed class CurrentUser(IHttpContextAccessor http, ITenantContext tenant, OrgsDbContext db) : ICurrentUser
{
    private OrgRole? _role;
    private bool _loaded;

    private ClaimsPrincipal? Principal => http.HttpContext?.User;

    public bool IsAuthenticated => Principal?.Identity?.IsAuthenticated == true && UserId != Guid.Empty;

    public Guid UserId => Principal?.UserId() ?? Guid.Empty;

    public Guid OrgId => tenant.OrgId;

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
