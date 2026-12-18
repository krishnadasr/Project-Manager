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

/// <summary>
/// Scoped tenant: the signed-in user's org claim, unless code runs "as" an org with <see cref="Use"/>
/// (sign-up creating the first org, invite accept, outbox handlers). Hosts without HTTP pass no accessor.
/// </summary>
public sealed class TenantContext(IHttpContextAccessor? http = null) : ITenantContext
{
    public const string OrgClaim = "org_id";

    private Guid? _override;

    public Guid OrgId => _override ?? FromClaims();

    public IDisposable Use(Guid orgId)
    {
        var previous = _override;
        _override = orgId;
        return new Restore(() => _override = previous);
    }

    private Guid FromClaims()
    {
        var user = http?.HttpContext?.User;
        return user?.Identity?.IsAuthenticated == true
            && Guid.TryParse(user.FindFirst(OrgClaim)?.Value, out var id) ? id : Guid.Empty;
    }

    private sealed class Restore(Action undo) : IDisposable
    {
        public void Dispose() => undo();
    }
}
