using System.ComponentModel.DataAnnotations;
using System.Text.Json.Nodes;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.EntityFrameworkCore;
using Orgs.Application;
using Orgs.Infrastructure;
using Platform;

namespace Orgs.Endpoints;

/// <summary>Org invite form.</summary>
/// <param name="Email">Email address.</param>
/// <param name="Role">Org role given on joining.</param>
public sealed record InviteRequest(string Email, OrgRole Role);

public static class OrgEndpoints
{
    /// <summary>Maps /api/permissions and /api/org/* (members, invites).</summary>
    /// <param name="app">The route builder.</param>
    public static void MapOrgEndpoints(this IEndpointRouteBuilder app)
    {
        app.MapGet("/api/permissions", () => Results.Ok(new { org = Permissions.Org, project = Permissions.Project }));

        var org = app.MapGroup("/api/org");

        org.MapGet("/members", async (IOrgsApi orgs, CancellationToken ct) => Results.Ok(await orgs.GetMembersAsync(ct)))
            .RequireOrgPermission(Permissions.OrgMembersView);
        org.MapGet("/members/all", async (IOrgsApi orgs, CancellationToken ct) => Results.Ok(await orgs.GetMembersAsync(ct, deactivated: true)))
            .RequireOrgPermission(Permissions.OrgMembersManage);

        org.MapPatch("/members/{userId:guid}", UpdateMember).RequireOrgPermission(Permissions.OrgMembersManage);

        org.MapGet("/invites", async (OrgsDbContext db, CancellationToken ct) =>
        {
            var now = DateTimeOffset.UtcNow;
            return Results.Ok(await db.Invites.Where(i => i.AcceptedAt == null)
                .OrderByDescending(i => i.CreatedAt)
                .Select(i => new { i.Id, i.Email, i.Role, i.InvitedByName, i.CreatedAt, Expired = i.ExpiresAt <= now })
                .ToListAsync(ct));
        }).RequireOrgPermission(Permissions.OrgMembersInvite);

        org.MapPost("/invites", Invite).RequireOrgPermission(Permissions.OrgMembersInvite);

        org.MapPost("/invites/{id:guid}/resend", async (Guid id, OrgsDbContext db, IOrgsApi orgs, CancellationToken ct) =>
        {
            var address = await db.Invites.Where(i => i.Id == id).Select(i => i.Email).FirstOrDefaultAsync(ct);
            return address is not null && await orgs.ResendInviteAsync(address, ct) ? Results.NoContent() : PermissionFilters.NotFound();
        }).RequireOrgPermission(Permissions.OrgMembersInvite);

        org.MapDelete("/invites/{id:guid}", async (Guid id, OrgsDbContext db, IAuditLog audit, CancellationToken ct) =>
        {
            if (await db.Invites.FirstOrDefaultAsync(i => i.Id == id && i.AcceptedAt == null, ct) is not { } invite)
            {
                return PermissionFilters.NotFound();
            }

            db.Invites.Remove(invite);
            await audit.WriteAsync(AuditActions.InviteCancelled, invite.Email, ct: ct);
            return Results.NoContent();
        }).RequireOrgPermission(Permissions.OrgMembersInvite);
    }

    /// <summary>POST /api/org/invites: invites an email with a role (only an Owner may invite an Owner).</summary>
    /// <param name="req">Email and role.</param>
    /// <param name="orgs">Orgs module API.</param>
    /// <param name="me">The current user.</param>
    /// <param name="ct">Cancels the request.</param>
    private static async Task<IResult> Invite(InviteRequest req, IOrgsApi orgs, ICurrentUser me, CancellationToken ct)
    {
        if (!new EmailAddressAttribute().IsValid(req.Email) || string.IsNullOrWhiteSpace(req.Email))
        {
            return Results.ValidationProblem(new Dictionary<string, string[]> { ["email"] = ["Enter a valid email address."] });
        }

        if (req.Role == OrgRole.Owner && await me.GetOrgRoleAsync(ct) != OrgRole.Owner)
        {
            return PermissionFilters.Forbidden();
        }

        return await orgs.InviteAsync(req.Email, req.Role, me.Name, ct) switch
        {
            InviteOutcome.Sent => Results.NoContent(),
            InviteOutcome.AlreadyMember => Results.Problem(statusCode: 409, title: "This person is already a member."),
            _ => LimitReached(),
        };
    }

    /// <summary>409 problem: the Free plan's 10 users are used.</summary>
    public static IResult LimitReached() =>
        Results.Problem(statusCode: 409, type: "plan-limit", title: "The Free plan allows up to 10 users. Upgrade to add more people.");

    /// <summary>PATCH /api/org/members/{userId}. Body fields present are changed: "role" and/or "reportsToUserId" (null clears the manager).</summary>
    /// <param name="userId">The member to change.</param>
    /// <param name="body">Raw JSON body (so a missing field differs from null).</param>
    /// <param name="db">Orgs database.</param>
    /// <param name="me">The current user.</param>
    /// <param name="audit">Audit log.</param>
    /// <param name="ct">Cancels the request.</param>
    private static async Task<IResult> UpdateMember(Guid userId, JsonObject body, OrgsDbContext db, ICurrentUser me, IAuditLog audit, CancellationToken ct)
    {
        var member = await db.Members.FirstOrDefaultAsync(m => m.UserId == userId, ct);
        if (member is null)
        {
            return PermissionFilters.NotFound();
        }

        var myRole = await me.GetOrgRoleAsync(ct);
        string? roleChange = null;
        if (body.TryGetPropertyValue("role", out var roleNode))
        {
            if (!Enum.TryParse<OrgRole>(roleNode?.GetValue<string>(), out var role))
            {
                return Results.ValidationProblem(new Dictionary<string, string[]> { ["role"] = ["Unknown role."] });
            }

            // Only an Owner grants or removes Owner, and an org keeps at least one Owner.
            if ((role == OrgRole.Owner || member.Role == OrgRole.Owner) && myRole != OrgRole.Owner)
            {
                return PermissionFilters.Forbidden();
            }

            if (member.Role == OrgRole.Owner && role != OrgRole.Owner && await db.Members.CountAsync(m => m.Role == OrgRole.Owner && m.DeactivatedAt == null && m.UserId != userId, ct) == 0)
            {
                return Results.Problem(statusCode: 409, title: "An organization needs at least one Owner.");
            }

            if (member.Role != role)
            {
                roleChange = $"{member.Role} to {role}";
                member.Role = role;
            }
        }

        if (body.TryGetPropertyValue("reportsToUserId", out var managerNode))
        {
            var managerId = managerNode is null ? (Guid?)null : Guid.Parse(managerNode.GetValue<string>());
            if (managerId is { } m && !await IsValidManagerAsync(db, userId, m, ct))
            {
                return Results.ValidationProblem(new Dictionary<string, string[]> { ["reportsToUserId"] = ["Pick another member who doesn't report to this person."] });
            }

            member.ReportsToUserId = managerId;
        }

        if (roleChange is not null)
        {
            await audit.WriteAsync(AuditActions.RoleChanged, detail: roleChange, targetUserId: userId, ct: ct); // saves the change with it
        }

        await db.SaveChangesAsync(ct);
        return Results.NoContent();
    }

    /// <summary>The manager must be another member, and the line must not loop back.</summary>
    /// <param name="db">Orgs database.</param>
    /// <param name="userId">The member getting a manager.</param>
    /// <param name="managerId">The proposed manager.</param>
    /// <param name="ct">Cancels the request.</param>
    private static async Task<bool> IsValidManagerAsync(OrgsDbContext db, Guid userId, Guid managerId, CancellationToken ct)
    {
        var lines = await db.Members.ToDictionaryAsync(m => m.UserId, m => m.ReportsToUserId, ct);
        Guid? cursor = managerId;
        for (var hops = 0; cursor is { } c && hops <= lines.Count; hops++)
        {
            if (c == userId || !lines.TryGetValue(c, out var next))
            {
                return false;
            }

            cursor = next;
        }

        return true;
    }
}
