using System.Security.Claims;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;

namespace Platform;

/// <summary>The signed-in user and their role in the current org (loaded from the database each request).</summary>
public interface ICurrentUser
{
    Guid UserId { get; }
    Guid OrgId { get; }
    string Name { get; }
    bool IsAuthenticated { get; }

    /// <summary>Null when the user is not (or no longer) a member of the org in their cookie.</summary>
    Task<OrgRole?> GetOrgRoleAsync(CancellationToken ct = default);
}

public sealed record ProjectAccess(Guid ProjectId, string Key, string Name, bool IsArchived, OrgRole OrgRole, ProjectRole? Role, IReadOnlySet<string> Permissions)
{
    public bool Can(string permission) => Permissions.Contains(permission);
}

/// <summary>Implemented by the Projects module. Null = the project does not exist for this user (answer 404, never 403).</summary>
public interface IProjectAccess
{
    Task<ProjectAccess?> GetAsync(Guid projectId, CancellationToken ct = default);
}

public static class ClaimsExtensions
{
    public static Guid UserId(this ClaimsPrincipal user) =>
        Guid.TryParse(user.FindFirstValue(ClaimTypes.NameIdentifier), out var id) ? id : Guid.Empty;
}

public static class PermissionFilters
{
    /// <summary>401 if signed out, 403 if the user's org role lacks the permission.</summary>
    public static TBuilder RequireOrgPermission<TBuilder>(this TBuilder builder, string permission)
        where TBuilder : IEndpointConventionBuilder =>
        builder.AddEndpointFilter(async (ctx, next) =>
        {
            var me = ctx.HttpContext.RequestServices.GetRequiredService<ICurrentUser>();
            if (!me.IsAuthenticated)
            {
                return Results.Problem(statusCode: 401, title: "Sign in first.");
            }

            return Permissions.OrgHas(await me.GetOrgRoleAsync(ctx.HttpContext.RequestAborted), permission)
                ? await next(ctx)
                : Forbidden();
        });

    /// <summary>Reads the {projectId} route value. 404 if the project isn't visible to the user, 403 if the permission is missing.</summary>
    public static TBuilder RequireProjectPermission<TBuilder>(this TBuilder builder, string permission)
        where TBuilder : IEndpointConventionBuilder =>
        builder.AddEndpointFilter(async (ctx, next) =>
        {
            var http = ctx.HttpContext;
            if (!http.RequestServices.GetRequiredService<ICurrentUser>().IsAuthenticated)
            {
                return Results.Problem(statusCode: 401, title: "Sign in first.");
            }

            if (!Guid.TryParse(http.GetRouteValue("projectId")?.ToString(), out var projectId))
            {
                return NotFound();
            }

            var access = await http.RequestServices.GetRequiredService<IProjectAccess>().GetAsync(projectId, http.RequestAborted);
            if (access is null)
            {
                return NotFound();
            }

            if (!access.Can(permission))
            {
                return access.IsArchived ? Archived() : Forbidden();
            }

            http.Items[nameof(ProjectAccess)] = access;
            return await next(ctx);
        });

    /// <summary>The access checked by <see cref="RequireProjectPermission"/> for this request.</summary>
    public static ProjectAccess ProjectAccess(this HttpContext http) => (ProjectAccess)http.Items[nameof(ProjectAccess)]!;

    public static IResult NotFound() => Results.Problem(statusCode: 404, title: "Not found.");

    public static IResult Forbidden() => Results.Problem(statusCode: 403, title: "You don't have permission to do this.");

    public static IResult Archived() => Results.Problem(statusCode: 403, title: "This project is archived and read-only.");
}
