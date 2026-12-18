using System.Security.Claims;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;

namespace Platform;

/// <summary>The signed-in user and their role in the current org (loaded from the database each request).</summary>
public interface ICurrentUser
{
    /// <summary>Signed-in user's id (Guid.Empty when signed out).</summary>
    Guid UserId { get; }
    /// <summary>Org the user is working in.</summary>
    Guid OrgId { get; }
    /// <summary>Display name.</summary>
    string Name { get; }
    /// <summary>True when signed in.</summary>
    bool IsAuthenticated { get; }

    /// <summary>The user's role in the current org. Null when they are not (or no longer) a member.</summary>
    /// <param name="ct">Cancels the lookup.</param>
    Task<OrgRole?> GetOrgRoleAsync(CancellationToken ct = default);
}

/// <summary>The current user's access to one project.</summary>
/// <param name="ProjectId">The project.</param>
/// <param name="Key">Project key, e.g. "MA".</param>
/// <param name="Name">Project name.</param>
/// <param name="IsArchived">True when archived (read-only).</param>
/// <param name="OrgRole">The user's org role.</param>
/// <param name="Role">Their project role, if a member.</param>
/// <param name="Permissions">Effective permission names.</param>
public sealed record ProjectAccess(Guid ProjectId, string Key, string Name, bool IsArchived, OrgRole OrgRole, ProjectRole? Role, IReadOnlySet<string> Permissions)
{
    /// <summary>True when the user has this project permission.</summary>
    /// <param name="permission">A permission name from <see cref="Platform.Permissions"/>.</param>
    public bool Can(string permission) => Permissions.Contains(permission);
}

/// <summary>Implemented by the Projects module. Null = the project does not exist for this user (answer 404, never 403).</summary>
public interface IProjectAccess
{
    /// <summary>The current user's access to a project, or null if they can't see it.</summary>
    /// <param name="projectId">The project to check.</param>
    /// <param name="ct">Cancels the lookup.</param>
    Task<ProjectAccess?> GetAsync(Guid projectId, CancellationToken ct = default);
}

public static class ClaimsExtensions
{
    /// <summary>The signed-in user's id from the cookie claims, or Guid.Empty.</summary>
    /// <param name="user">The request's user.</param>
    public static Guid UserId(this ClaimsPrincipal user) =>
        Guid.TryParse(user.FindFirstValue(ClaimTypes.NameIdentifier), out var id) ? id : Guid.Empty;
}

public static class PermissionFilters
{
    /// <summary>Endpoint filter: 401 if signed out, 403 if the user's org role lacks the permission.</summary>
    /// <param name="builder">The endpoint to protect.</param>
    /// <param name="permission">The org permission required.</param>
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

    /// <summary>Endpoint filter on the {projectId} route value: 404 if the project isn't visible, 403 if the permission is missing.</summary>
    /// <param name="builder">The endpoint to protect.</param>
    /// <param name="permission">The project permission required.</param>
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
    /// <param name="http">The current request.</param>
    public static ProjectAccess ProjectAccess(this HttpContext http) => (ProjectAccess)http.Items[nameof(ProjectAccess)]!;

    /// <summary>404 problem response.</summary>
    public static IResult NotFound() => Results.Problem(statusCode: 404, title: "Not found.");

    /// <summary>403 problem response: missing permission.</summary>
    public static IResult Forbidden() => Results.Problem(statusCode: 403, title: "You don't have permission to do this.");

    /// <summary>403 problem response: the project is archived.</summary>
    public static IResult Archived() => Results.Problem(statusCode: 403, title: "This project is archived and read-only.");
}
