using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Orgs.Domain;
using Orgs.Infrastructure;
using Platform;

namespace Orgs.Application;

/// <summary>Member names as the app shows them.</summary>
internal static class People
{
    /// <summary>"Ravi N.", or "Ravi N. (deactivated)".</summary>
    /// <param name="m">The member.</param>
    public static string NameOf(OrgMember m) => m.DeactivatedAt is null ? m.Name : $"{m.Name} (deactivated)";
}

/// <summary>Writes audit entries. In this module the caller's pending changes are saved with the entry, so neither exists without the other.</summary>
internal sealed class AuditLog(OrgsDbContext db, TenantContext tenant, TimeProvider time, IHttpContextAccessor? http = null) : IAuditLog
{
    /// <inheritdoc />
    public Task WriteAsync(string action, string? target = null, string? detail = null, Guid? targetUserId = null, CancellationToken ct = default) =>
        AddAsync(http?.HttpContext?.User.UserId() is { } id && id != Guid.Empty ? id : null, action, target, detail, targetUserId, ct);

    /// <inheritdoc />
    public async Task WriteAsAsync(Guid orgId, Guid userId, string action, string? detail = null, CancellationToken ct = default)
    {
        using var asOrg = tenant.Use(orgId);
        await AddAsync(userId, action, null, detail, null, ct);
    }

    private async Task AddAsync(Guid? actor, string action, string? target, string? detail, Guid? targetUserId, CancellationToken ct)
    {
        var request = http?.HttpContext?.Request;
        db.Audit.Add(new AuditEntry
        {
            At = time.GetUtcNow(), ActorUserId = actor, Action = action, Target = Cut(target, 300), TargetUserId = targetUserId, Detail = Cut(detail, 500),
            Ip = request?.HttpContext.Connection.RemoteIpAddress?.ToString(), UserAgent = Cut(request?.Headers.UserAgent.ToString(), 300),
        });
        await db.SaveChangesAsync(ct);
    }

    private static string? Cut(string? s, int max) => string.IsNullOrEmpty(s) ? null : s.Length > max ? s[..max] : s;
}

/// <summary>Removes audit entries older than Audit:RetentionDays (365). The only delete the database trigger lets through, and only for old rows.</summary>
public sealed class AuditRetentionJob(IServiceProvider services, IConfiguration config) : IHourlyJob
{
    /// <summary>One pass.</summary>
    /// <param name="now">The current instant.</param>
    /// <param name="ct">Cancels the pass.</param>
    public async Task RunAsync(DateTimeOffset now, CancellationToken ct)
    {
        var before = now.AddDays(-Math.Max(30, config.GetValue("Audit:RetentionDays", 365)));
        await using var scope = services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<OrgsDbContext>();
        await using var tx = await db.Database.BeginTransactionAsync(ct);
        await db.Database.ExecuteSqlRawAsync("SET LOCAL pm.audit_purge = 'on'", ct);
        await db.Audit.IgnoreQueryFilters().Where(a => a.At < before).ExecuteDeleteAsync(ct);
        await tx.CommitAsync(ct);
    }
}
