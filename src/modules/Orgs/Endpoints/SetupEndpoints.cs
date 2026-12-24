using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.EntityFrameworkCore;
using Orgs.Application;
using Orgs.Infrastructure;
using Platform;

namespace Orgs.Endpoints;

/// <summary>"Getting started" (FR-13.2): what is done, and hiding the card. Org admins only.</summary>
public static class SetupEndpoints
{
    /// <summary>Maps /api/org/setup.</summary>
    /// <param name="app">The route builder.</param>
    public static void MapSetupEndpoints(this IEndpointRouteBuilder app)
    {
        app.MapGet("/api/org/setup", async (IOrgsApi orgs, CancellationToken ct) => Results.Ok(await orgs.GetSetupAsync(ct))).RequireOrgPermission(Permissions.OrgAdmin);
        app.MapPost("/api/org/setup/close", async (OrgsDbContext db, TimeProvider time, CancellationToken ct) =>
        {
            var (org, now) = (db.CurrentOrgId, time.GetUtcNow());
            await db.Orgs.Where(o => o.Id == org).ExecuteUpdateAsync(s => s.SetProperty(o => o.SetupClosedAt, now), ct);
            return Results.NoContent();
        }).RequireOrgPermission(Permissions.OrgAdmin);
    }
}
