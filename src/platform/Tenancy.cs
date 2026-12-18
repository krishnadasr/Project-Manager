using Microsoft.AspNetCore.Http;

namespace Platform;

/// <summary>Every tenant-owned entity implements this; ModuleDbContext filters and stamps it.</summary>
public interface IOrgScoped
{
    Guid OrgId { get; set; }
}

/// <summary>The org of the current request. Guid.Empty means "no tenant": queries return nothing, writes are refused.</summary>
public interface ITenantContext
{
    Guid OrgId { get; }
}

public sealed class HttpTenantContext(IHttpContextAccessor http) : ITenantContext
{
    public const string OrgClaim = "org_id";

    public Guid OrgId
    {
        get
        {
            var user = http.HttpContext?.User;
            return user?.Identity?.IsAuthenticated == true
                && Guid.TryParse(user.FindFirst(OrgClaim)?.Value, out var id) ? id : Guid.Empty;
        }
    }
}

/// <summary>For hosts with no signed-in user (worker). Sees no tenant data.</summary>
public sealed class NoTenantContext : ITenantContext
{
    public Guid OrgId => Guid.Empty;
}
