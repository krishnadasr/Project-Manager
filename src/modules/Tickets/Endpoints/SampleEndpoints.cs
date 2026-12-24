using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Platform;
using Tickets.Application;

namespace Tickets.Endpoints;

/// <summary>Creating the sample project (FR-13.3). Deleting it is DELETE /api/projects/{projectId}/sample.</summary>
public static class SampleEndpoints
{
    /// <summary>Maps POST /api/projects/sample.</summary>
    /// <param name="app">The route builder.</param>
    public static void MapSampleEndpoints(this IEndpointRouteBuilder app) =>
        app.MapPost("/api/projects/sample", async (SampleSeeder seeder, CancellationToken ct) => Results.Ok(new { Id = await seeder.CreateAsync(ct) }))
            .RequireOrgPermission(Permissions.ProjectCreate);
}
