using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.EntityFrameworkCore;
using Orgs.Application;
using Orgs.Domain;
using Orgs.Infrastructure;
using Platform;

namespace Orgs.Endpoints;

/// <summary>Create or save a team.</summary>
/// <param name="Name">Team name.</param>
/// <param name="LeadUserId">The lead; must be one of the members.</param>
/// <param name="MemberIds">Everyone in the team.</param>
/// <param name="Archived">Archive (true) or restore (false).</param>
public sealed record TeamRequest(string? Name, Guid? LeadUserId, Guid[]? MemberIds, bool Archived = false);

/// <summary>Add leave.</summary>
/// <param name="StartDate">First day.</param>
/// <param name="EndDate">Last day.</param>
/// <param name="HalfDay">Half of each day.</param>
/// <param name="Reason">Private note, for the person only.</param>
public sealed record TimeOffRequest(DateOnly StartDate, DateOnly EndDate, bool HalfDay = false, string? Reason = null);

/// <summary>FR-2: directory, profiles, teams and leave.</summary>
public static class PeopleEndpoints
{
    /// <summary>Maps /api/people, /api/org/teams and /api/me/time-off.</summary>
    /// <param name="app">The route builder.</param>
    public static void MapPeopleEndpoints(this IEndpointRouteBuilder app)
    {
        app.MapGet("/api/people", Directory).RequireOrgPermission(Permissions.OrgMembersView);
        // Checks inside: a guest may read their own profile (their Profile page needs it), nobody else's.
        app.MapGet("/api/people/{userId:guid}", Profile);

        app.MapGet("/api/org/teams", Teams).RequireOrgPermission(Permissions.OrgMembersView);
        app.MapPost("/api/org/teams", (TeamRequest req, OrgsDbContext db, CancellationToken ct) => SaveTeam(null, req, db, ct)).RequireOrgPermission(Permissions.OrgAdmin);
        app.MapPut("/api/org/teams/{teamId:guid}", (Guid teamId, TeamRequest req, OrgsDbContext db, CancellationToken ct) => SaveTeam(teamId, req, db, ct)).RequireOrgPermission(Permissions.OrgAdmin);

        var off = app.MapGroup("/api/me/time-off").AddEndpointFilter(async (ctx, next) =>
            await ((ICurrentUser)ctx.HttpContext.RequestServices.GetService(typeof(ICurrentUser))!).GetOrgRoleAsync(ctx.HttpContext.RequestAborted) is not null
                ? await next(ctx) : Results.Problem(statusCode: 401, title: "Sign in first."));
        off.MapGet("/", async (OrgsDbContext db, ICurrentUser me, CancellationToken ct) => Results.Ok(await db.TimeOff.Where(t => t.UserId == me.UserId)
            .OrderByDescending(t => t.StartDate).Select(t => new { t.Id, t.StartDate, t.EndDate, t.HalfDay, t.Reason }).ToListAsync(ct)));
        off.MapPost("/", AddTimeOff);
        off.MapDelete("/{timeOffId:guid}", async (Guid timeOffId, OrgsDbContext db, ICurrentUser me, CancellationToken ct) =>
            await db.TimeOff.Where(t => t.Id == timeOffId && t.UserId == me.UserId).ExecuteDeleteAsync(ct) > 0 ? Results.NoContent() : PermissionFilters.NotFound());
    }

    /// <summary>GET /api/people: active people with their teams and manager; the page filters on the client.</summary>
    private static async Task<IResult> Directory(OrgsDbContext db, TimeProvider time, CancellationToken ct)
    {
        var members = await db.Members.AsNoTracking().Where(m => m.DeactivatedAt == null).OrderBy(m => m.Name).ToListAsync(ct);
        var names = members.ToDictionary(m => m.UserId, m => m.Name);
        var teams = (await (from tm in db.TeamMembers join t in db.Teams on tm.TeamId equals t.Id where t.ArchivedAt == null select new { tm.UserId, t.Id, t.Name }).ToListAsync(ct))
            .ToLookup(x => x.UserId, x => new { x.Id, x.Name });
        var today = await TodayAsync(db, time, ct);
        var away = (await db.TimeOff.Where(t => t.StartDate <= today && t.EndDate >= today).Select(t => t.UserId).ToListAsync(ct)).ToHashSet();
        return Results.Ok(members.Select(m => new
        {
            m.UserId, m.Name, m.Email, m.Role, m.Title, m.Skills, m.ReportsToUserId, Teams = teams[m.UserId],
            Manager = m.ReportsToUserId is { } id ? names.GetValueOrDefault(id) : null, OnLeave = away.Contains(m.UserId),
        }));
    }

    /// <summary>GET /api/people/{userId}: one profile, also of a deactivated person. Leave dates go to the person, their managers and admins; the reason to nobody else.</summary>
    private static async Task<IResult> Profile(Guid userId, OrgsDbContext db, ICurrentUser me, IUserClock clock, TimeProvider time, CancellationToken ct)
    {
        if (await me.GetOrgRoleAsync(ct) is not { } role)
        {
            return Results.Problem(statusCode: 401, title: "Sign in first.");
        }

        if (userId != me.UserId && !Permissions.OrgHas(role, Permissions.OrgMembersView))
        {
            return PermissionFilters.Forbidden();
        }

        var all = await db.Members.AsNoTracking().ToListAsync(ct);
        if (all.FirstOrDefault(x => x.UserId == userId) is not { } m)
        {
            return PermissionFilters.NotFound();
        }

        object? Ref(Guid? id) => all.FirstOrDefault(x => x.UserId == id) is { } p ? new { p.UserId, Name = People.NameOf(p) } : null;
        var today = await TodayAsync(db, time, ct);
        var leave = await db.TimeOff.Where(t => t.UserId == userId && t.EndDate >= today).OrderBy(t => t.StartDate)
            .Select(t => new { t.StartDate, t.EndDate, t.HalfDay }).ToListAsync(ct);
        var seesDates = userId == me.UserId || Permissions.OrgHas(role, Permissions.OrgAdmin) || IsAbove(all, me.UserId, m);
        return Results.Ok(new
        {
            m.UserId, Name = People.NameOf(m), m.Email, m.Role, m.Title, m.Skills, m.WeeklyHours, m.JoinedAt, Active = m.DeactivatedAt is null,
            (await clock.GetAsync(userId, ct)).TimeZone,
            Teams = await (from tm in db.TeamMembers join t in db.Teams on tm.TeamId equals t.Id where tm.UserId == userId && t.ArchivedAt == null orderby t.Name
                           select new { t.Id, t.Name, Lead = t.LeadUserId == userId }).ToListAsync(ct),
            Manager = Ref(m.ReportsToUserId),
            Reports = all.Where(x => x.ReportsToUserId == userId && x.DeactivatedAt is null).OrderBy(x => x.Name).Select(x => new { x.UserId, x.Name }),
            OnLeave = leave.Any(t => t.StartDate <= today),
            TimeOff = seesDates ? leave : null,
        });
    }

    /// <summary>True when the user is somewhere above the member in the reporting line.</summary>
    private static bool IsAbove(List<OrgMember> all, Guid userId, OrgMember member)
    {
        var next = member.ReportsToUserId;
        for (var hops = 0; next is { } id && hops <= all.Count; hops++)
        {
            if (id == userId)
            {
                return true;
            }

            next = all.FirstOrDefault(x => x.UserId == id)?.ReportsToUserId;
        }

        return false;
    }

    /// <summary>GET /api/org/teams: every team, archived ones last.</summary>
    private static async Task<IResult> Teams(OrgsDbContext db, CancellationToken ct)
    {
        var teams = await db.Teams.AsNoTracking().OrderBy(t => t.ArchivedAt != null).ThenBy(t => t.Name).ToListAsync(ct);
        var members = (await db.TeamMembers.ToListAsync(ct)).ToLookup(m => m.TeamId, m => m.UserId);
        return Results.Ok(teams.Select(t => new { t.Id, t.Name, t.LeadUserId, Archived = t.ArchivedAt != null, MemberIds = members[t.Id] }));
    }

    /// <summary>POST and PUT teams: saves name, lead, members and archived state in one go.</summary>
    private static async Task<IResult> SaveTeam(Guid? teamId, TeamRequest req, OrgsDbContext db, CancellationToken ct)
    {
        var team = teamId is null ? null : await db.Teams.FirstOrDefaultAsync(t => t.Id == teamId, ct);
        if (teamId is not null && team is null)
        {
            return PermissionFilters.NotFound();
        }

        var name = req.Name?.Trim() ?? "";
        if (name.Length is 0 or > 100)
        {
            return Invalid("name", "Enter a team name (up to 100 characters).");
        }

        if (await db.Teams.AnyAsync(t => t.Id != teamId && t.ArchivedAt == null && t.Name.ToLower() == name.ToLower(), ct))
        {
            return Invalid("name", "There is already a team with this name.");
        }

        var current = await db.TeamMembers.Where(m => m.TeamId == teamId).ToListAsync(ct);
        var wanted = (req.MemberIds ?? []).Concat(req.LeadUserId is { } lead ? [lead] : []).Distinct().ToList();
        var added = wanted.Except(current.Select(m => m.UserId)).ToList();
        if (await db.Members.CountAsync(m => added.Contains(m.UserId) && m.DeactivatedAt == null, ct) != added.Count)
        {
            return Invalid("memberIds", "Pick active people of this organization.");
        }

        if (team is null)
        {
            team = new Team { Name = name };
            db.Teams.Add(team);
        }

        (team.Name, team.LeadUserId, team.ArchivedAt) = (name, req.LeadUserId, req.Archived ? team.ArchivedAt ?? DateTimeOffset.UtcNow : null);
        db.TeamMembers.RemoveRange(current.Where(m => !wanted.Contains(m.UserId)));
        db.TeamMembers.AddRange(added.Select(id => new TeamMember { TeamId = team.Id, UserId = id }));
        await db.SaveChangesAsync(ct);
        return Results.Ok(new { team.Id });
    }

    /// <summary>POST /api/me/time-off: adds the caller's leave.</summary>
    private static async Task<IResult> AddTimeOff(TimeOffRequest req, OrgsDbContext db, ICurrentUser me, CancellationToken ct)
    {
        if (req.StartDate == default || req.EndDate < req.StartDate || req.EndDate > req.StartDate.AddDays(365))
        {
            return Invalid("endDate", "The last day must be on or after the first day, within a year.");
        }

        if (await db.TimeOff.AnyAsync(t => t.UserId == me.UserId && t.StartDate <= req.EndDate && t.EndDate >= req.StartDate, ct))
        {
            return Invalid("startDate", "You already have time off in these dates.");
        }

        if (req.Reason?.Length > 200)
        {
            return Invalid("reason", "Keep the note under 200 characters.");
        }

        db.TimeOff.Add(new TimeOff { UserId = me.UserId, StartDate = req.StartDate, EndDate = req.EndDate, HalfDay = req.HalfDay, Reason = string.IsNullOrWhiteSpace(req.Reason) ? null : req.Reason.Trim() });
        await db.SaveChangesAsync(ct);
        return Results.NoContent();
    }

    private static async Task<DateOnly> TodayAsync(OrgsDbContext db, TimeProvider time, CancellationToken ct) =>
        Dates.DateIn(time.GetUtcNow(), await db.Orgs.Where(o => o.Id == db.CurrentOrgId).Select(o => o.TimeZone).FirstAsync(ct));

    /// <summary>400 with one field error.</summary>
    internal static IResult Invalid(string field, string message) => Results.ValidationProblem(new Dictionary<string, string[]> { [field] = [message] });
}
