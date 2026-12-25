using System.Text.RegularExpressions;
using Microsoft.EntityFrameworkCore;
using Orgs.Application;
using Orgs.Domain;
using Platform;
using Projects.Domain;
using Projects.Infrastructure;

namespace Projects.Application;

/// <summary>A joined project member.</summary>
/// <param name="UserId">The user's id.</param>
/// <param name="Name">Display name.</param>
/// <param name="Role">Project role (escalations and standups go to Team Leads and PMs).</param>
public sealed record PersonInfo(Guid UserId, string Name, ProjectRole Role, bool Active = true);

/// <summary>A workflow status.</summary>
/// <param name="Id">Status id.</param>
/// <param name="Name">Status name.</param>
/// <param name="Category">To do, in progress or done.</param>
/// <param name="Position">Order on the board.</param>
/// <param name="WipLimit">Column limit; null = none.</param>
public sealed record StatusInfo(Guid Id, string Name, StatusCategory Category, int Position, int? WipLimit);

/// <summary>A live (not archived) project the current user can open, with their rights and its statuses.</summary>
/// <param name="Id">Project id.</param>
/// <param name="Key">Project key, e.g. "MA".</param>
/// <param name="Name">Project name.</param>
/// <param name="Role">The user's project role, if a member.</param>
/// <param name="Permissions">Effective permission names.</param>
/// <param name="Statuses">Statuses in board order.</param>
/// <param name="IsSample">The sample project.</param>
public sealed record VisibleProject(Guid Id, string Key, string Name, ProjectRole? Role, IReadOnlySet<string> Permissions, IReadOnlyList<StatusInfo> Statuses, bool IsSample = false);

/// <summary>A project's sprint and estimation settings (FR-3.7, FR-3.8, FR-5.5).</summary>
/// <param name="LengthDays">Default sprint length in days.</param>
/// <param name="StartDay">Weekday new sprints start on.</param>
/// <param name="WorkingDays">Working weekdays.</param>
/// <param name="Holidays">Days off.</param>
/// <param name="NamePattern">Name pattern, e.g. "Sprint {n}".</param>
/// <param name="CarryOver">Where unfinished tickets go on complete.</param>
/// <param name="Estimates">Points, hours or both.</param>
/// <param name="PointScale">Allowed point values.</param>
/// <param name="TimeZone">IANA time zone where the project's day starts.</param>
/// <param name="EscalateAfterDays">Blocked tickets escalate after this many working days (FR-7.2).</param>
public sealed record SprintRules(
    int LengthDays, DayOfWeek StartDay, IReadOnlyList<DayOfWeek> WorkingDays, IReadOnlyList<DateOnly> Holidays,
    string NamePattern, CarryOverRule CarryOver, Estimates Estimates, PointScale PointScale, string TimeZone, int EscalateAfterDays = 2, decimal FocusFactor = 0.8m, bool RequirePoints = false)
{
    /// <summary>Today in the project's time zone, from the injected clock.</summary>
    public required DateOnly Today { get; init; }
    /// <summary>The sample project: nobody gets reminders or escalations about demo data.</summary>
    public bool IsSample { get; init; }
}

/// <summary>A live custom field (FR-3.6).</summary>
/// <param name="Id">Field id (the key of its value on tickets).</param>
/// <param name="Name">Label.</param>
/// <param name="Type">Kind of value.</param>
/// <param name="Required">Must be filled on create.</param>
/// <param name="AppliesTo">Ticket types; empty = all.</param>
/// <param name="Options">Choices for selects.</param>
public sealed record CustomFieldInfo(Guid Id, string Name, CustomFieldType Type, bool Required, IReadOnlyList<string> AppliesTo, IReadOnlyList<string> Options);

/// <summary>Public face of Projects for other modules (Tickets).</summary>
public interface IProjectsApi
{
    /// <summary>Live statuses in board order.</summary>
    /// <param name="projectId">The project.</param>
    /// <param name="ct">Cancels the request.</param>
    Task<IReadOnlyList<StatusInfo>> GetStatusesAsync(Guid projectId, CancellationToken ct = default);

    /// <summary>Resolves a current or former key (MA-142 keeps working after a rename).</summary>
    /// <param name="key">Project key, e.g. "MA".</param>
    /// <param name="ct">Cancels the request.</param>
    Task<Guid?> FindByKeyAsync(string key, CancellationToken ct = default);

    /// <summary>Joined members; deactivated ones too (so history keeps their name), marked not active. An assignee must be an active one.</summary>
    /// <param name="projectId">The project.</param>
    /// <param name="ct">Cancels the request.</param>
    Task<IReadOnlyList<PersonInfo>> GetPeopleAsync(Guid projectId, CancellationToken ct = default);

    /// <summary>Every live project the current user can see (My Day, Pulse, dashboard).</summary>
    /// <param name="ct">Cancels the request.</param>
    Task<IReadOnlyList<VisibleProject>> GetVisibleProjectsAsync(CancellationToken ct = default);

    /// <summary>Active people of the org who can open at least one of these projects (who a filter can be shared with).</summary>
    /// <param name="projectIds">Projects.</param>
    /// <param name="ct">Cancels the request.</param>
    Task<IReadOnlyList<MemberInfo>> GetViewersAsync(IReadOnlyCollection<Guid> projectIds, CancellationToken ct = default);

    /// <summary>Sprint and estimation settings (sprints, backlog, burndown).</summary>
    /// <param name="projectId">The project.</param>
    /// <param name="ct">Cancels the request.</param>
    Task<SprintRules> GetSprintRulesAsync(Guid projectId, CancellationToken ct = default);

    /// <summary>The project's key (for ticket keys in background jobs), or null.</summary>
    /// <param name="projectId">The project.</param>
    /// <param name="ct">Cancels the request.</param>
    Task<string?> GetKeyAsync(Guid projectId, CancellationToken ct = default);

    /// <summary>Live custom fields in order (deleted ones are hidden).</summary>
    /// <param name="projectId">The project.</param>
    /// <param name="ct">Cancels the request.</param>
    Task<IReadOnlyList<CustomFieldInfo>> GetCustomFieldsAsync(Guid projectId, CancellationToken ct = default);

    /// <summary>Live projects where the person has a seat, or that are in <paramref name="also"/> (deactivation wizard).</summary>
    Task<IReadOnlyList<Seat>> GetSeatsAsync(Guid userId, IReadOnlyCollection<Guid> also, CancellationToken ct = default);

    /// <summary>Gives someone's Project Manager or Team Lead role and project lead to another active member (who keeps a higher role).</summary>
    Task HandOverAsync(Guid projectId, Guid fromUserId, Guid toUserId, CancellationToken ct = default);

    /// <summary>The org's sample project; created empty (Scrum, the caller as Project Manager) when there is none yet.</summary>
    /// <param name="ct">Cancels the request.</param>
    Task<Guid> GetOrCreateSampleAsync(CancellationToken ct = default);

    /// <summary>Marks all seats of a person (de)activated.</summary>
    Task SetActiveAsync(Guid userId, bool active, CancellationToken ct = default);
}

internal sealed partial class ProjectsService(ProjectsDbContext db, ICurrentUser me, IOrgsApi orgs, TimeProvider time) : IProjectAccess, IProjectsApi
{
    /// <summary>The current user's role and effective permissions in a project; null if they can't see it.</summary>
    /// <param name="projectId">The project.</param>
    /// <param name="ct">Cancels the request.</param>
    public async Task<ProjectAccess?> GetAsync(Guid projectId, CancellationToken ct = default)
    {
        var orgRole = await me.GetOrgRoleAsync(ct);
        if (orgRole is not { } role)
        {
            return null;
        }

        // Global query filter: a project of another org is simply not found.
        var project = await db.Projects.AsNoTracking().FirstOrDefaultAsync(p => p.Id == projectId, ct);
        if (project is null)
        {
            return null;
        }

        var userId = me.UserId;
        var projectRole = await db.Members.Where(m => m.ProjectId == projectId && m.UserId == userId)
            .Select(m => (ProjectRole?)m.Role).FirstOrDefaultAsync(ct);
        var perms = Permissions.ForProject(role, projectRole, project.Visibility == Visibility.Org, project.ArchivedAt is not null);
        return perms.Count == 0 ? null : new ProjectAccess(project.Id, project.Key, project.Name, project.ArchivedAt is not null, role, projectRole, perms);
    }

    /// <summary>Live statuses in board order.</summary>
    /// <param name="projectId">The project.</param>
    /// <param name="ct">Cancels the request.</param>
    public async Task<IReadOnlyList<StatusInfo>> GetStatusesAsync(Guid projectId, CancellationToken ct = default) =>
        await db.Statuses.Where(s => s.ProjectId == projectId && s.DeletedAt == null).OrderBy(s => s.Position)
            .Select(s => new StatusInfo(s.Id, s.Name, s.Category, s.Position, s.WipLimit)).ToListAsync(ct);

    /// <summary>Project id for a current or former key.</summary>
    /// <param name="key">Project key, e.g. "MA".</param>
    /// <param name="ct">Cancels the request.</param>
    public async Task<Guid?> FindByKeyAsync(string key, CancellationToken ct = default)
    {
        var k = key.ToUpperInvariant();
        return await db.Keys.Where(x => x.Key == k).Select(x => (Guid?)x.ProjectId).FirstOrDefaultAsync(ct);
    }

    /// <summary>Joined members of the project.</summary>
    /// <param name="projectId">The project.</param>
    /// <param name="ct">Cancels the request.</param>
    public async Task<IReadOnlyList<PersonInfo>> GetPeopleAsync(Guid projectId, CancellationToken ct = default) =>
        await db.Members.Where(m => m.ProjectId == projectId && m.UserId != null).OrderBy(m => m.Name)
            .Select(m => new PersonInfo(m.UserId!.Value, m.Deactivated ? m.Name + " (deactivated)" : m.Name, m.Role, !m.Deactivated)).ToListAsync(ct);

    /// <inheritdoc />
    public async Task<IReadOnlyList<Seat>> GetSeatsAsync(Guid userId, IReadOnlyCollection<Guid> also, CancellationToken ct = default)
    {
        var projects = await db.Projects.AsNoTracking()
            .Where(p => p.ArchivedAt == null && (also.Contains(p.Id) || db.Members.Any(m => m.ProjectId == p.Id && m.UserId == userId))).OrderBy(p => p.Name).ToListAsync(ct);
        var ids = projects.Select(p => p.Id).ToList();
        var seats = (await db.Members.AsNoTracking().Where(m => ids.Contains(m.ProjectId) && m.UserId != null).OrderBy(m => m.Name).ToListAsync(ct)).ToLookup(m => m.ProjectId);
        return [.. projects.Select(p =>
        {
            var others = seats[p.Id].Where(m => m.UserId != userId && !m.Deactivated).Select(m => new PersonInfo(m.UserId!.Value, m.Name, m.Role)).ToList();
            var role = seats[p.Id].FirstOrDefault(m => m.UserId == userId)?.Role;
            return new Seat(p.Id, p.Key, p.Name, role, role == ProjectRole.ProjectManager && others.All(o => o.Role != ProjectRole.ProjectManager), others);
        })];
    }

    /// <inheritdoc />
    public async Task HandOverAsync(Guid projectId, Guid fromUserId, Guid toUserId, CancellationToken ct = default)
    {
        var seats = await db.Members.Where(m => m.ProjectId == projectId && (m.UserId == fromUserId || m.UserId == toUserId)).ToListAsync(ct);
        var (from, to) = (seats.FirstOrDefault(m => m.UserId == fromUserId), seats.FirstOrDefault(m => m.UserId == toUserId));
        if (from is { Role: ProjectRole.ProjectManager or ProjectRole.TeamLead } && to is not null && from.Role < to.Role) // enum order: highest role first
        {
            to.Role = from.Role;
        }

        if (to is not null && await db.Projects.FirstOrDefaultAsync(p => p.Id == projectId && p.LeadUserId == fromUserId, ct) is { } led)
        {
            led.LeadUserId = toUserId;
        }

        await db.SaveChangesAsync(ct);
    }

    /// <inheritdoc />
    public async Task<Guid> GetOrCreateSampleAsync(CancellationToken ct = default)
    {
        await using var tx = await db.Database.BeginTransactionAsync(ct);
        // Two quick clicks must not make two samples.
        await db.Database.ExecuteSqlAsync($"SELECT pg_advisory_xact_lock(hashtextextended({"sample:" + db.CurrentOrgId}, 0))", ct);
        if (await db.Projects.Where(p => p.IsSample).Select(p => (Guid?)p.Id).FirstOrDefaultAsync(ct) is { } existing)
        {
            return existing;
        }

        var creator = await orgs.GetMemberAsync(me.UserId, ct) ?? throw new InvalidOperationException("Only a member can create the sample.");
        var calendar = await orgs.GetCalendarAsync(ct);
        var project = new Project
        {
            Key = await SuggestKeyAsync(db, "Sample", ct), Name = "Sample project", Description = "Demo data to look around in. Delete it in one click when you are done.",
            Template = ProjectTemplate.Scrum, LeadUserId = me.UserId, Visibility = Visibility.Org, IsSample = true,
            TimeZone = calendar.TimeZone, WorkingDays = [.. calendar.WorkingDays], Holidays = [.. calendar.Holidays], CreatedBy = me.UserId,
        };
        db.Projects.Add(project);
        db.Keys.Add(new ProjectKey { ProjectId = project.Id, Key = project.Key });
        // The built-in statuses, not the org's own template: the demo history uses their names.
        db.Statuses.AddRange(WorkflowStatus.For(ProjectTemplate.Scrum).Select((s, i) => new WorkflowStatus { ProjectId = project.Id, Name = s.Name, Category = s.Category, Position = i }));
        db.Members.Add(new ProjectMember { ProjectId = project.Id, UserId = me.UserId, Email = creator.Email, Name = creator.Name, Role = ProjectRole.ProjectManager });
        await db.SaveChangesAsync(ct);
        await tx.CommitAsync(ct);
        return project.Id;
    }

    /// <inheritdoc />
    public Task SetActiveAsync(Guid userId, bool active, CancellationToken ct = default) =>
        db.Members.Where(m => m.UserId == userId).ExecuteUpdateAsync(s => s.SetProperty(m => m.Deactivated, !active), ct);

    /// <summary>Every live project the current user can see, with their permissions and statuses.</summary>
    /// <param name="ct">Cancels the request.</param>
    public async Task<IReadOnlyList<VisibleProject>> GetVisibleProjectsAsync(CancellationToken ct = default)
    {
        if (await me.GetOrgRoleAsync(ct) is not { } role)
        {
            return [];
        }

        var userId = me.UserId;
        var myRoles = await db.Members.Where(m => m.UserId == userId).ToDictionaryAsync(m => m.ProjectId, m => m.Role, ct);
        var projects = await db.Projects.AsNoTracking().Where(p => p.ArchivedAt == null).OrderBy(p => p.Name).ToListAsync(ct);
        var ids = projects.Select(p => p.Id).ToList();
        var statuses = (await db.Statuses.Where(s => ids.Contains(s.ProjectId) && s.DeletedAt == null).OrderBy(s => s.Position).ToListAsync(ct))
            .ToLookup(s => s.ProjectId, s => new StatusInfo(s.Id, s.Name, s.Category, s.Position, s.WipLimit));
        return projects
            .Select(p => (p, r: myRoles.TryGetValue(p.Id, out var r) ? r : (ProjectRole?)null))
            .Select(x => new VisibleProject(x.p.Id, x.p.Key, x.p.Name, x.r, Permissions.ForProject(role, x.r, x.p.Visibility == Visibility.Org, false), statuses[x.p.Id].ToList(), x.p.IsSample))
            .Where(x => x.Permissions.Count > 0)
            .ToList();
    }

    /// <inheritdoc />
    public async Task<IReadOnlyList<MemberInfo>> GetViewersAsync(IReadOnlyCollection<Guid> projectIds, CancellationToken ct = default)
    {
        var projects = await db.Projects.Where(p => projectIds.Contains(p.Id)).Select(p => new { p.Id, OrgVisible = p.Visibility == Visibility.Org }).ToListAsync(ct);
        var ids = projects.Select(p => p.Id).ToList();
        var seats = await db.Members.Where(m => ids.Contains(m.ProjectId) && m.UserId != null).ToDictionaryAsync(m => (m.ProjectId, m.UserId!.Value), m => m.Role, ct);
        return [.. (await orgs.GetMembersAsync(ct)).Where(m => projects.Any(p =>
            Permissions.ForProject(m.Role, seats.TryGetValue((p.Id, m.UserId), out var r) ? r : null, p.OrgVisible, false).Contains(Permissions.ProjectView)))];
    }

    /// <summary>Sprint and estimation settings of the project.</summary>
    /// <param name="projectId">The project.</param>
    /// <param name="ct">Cancels the request.</param>
    public async Task<SprintRules> GetSprintRulesAsync(Guid projectId, CancellationToken ct = default)
    {
        var p = await db.Projects.AsNoTracking().FirstAsync(x => x.Id == projectId, ct);
        return new SprintRules(p.SprintLengthDays, p.SprintStartDay, p.WorkingDays.Select(d => (DayOfWeek)d).ToList(), p.Holidays,
            p.SprintNamePattern, p.CarryOver, p.Estimates, p.PointScale, p.TimeZone, p.EscalateAfterDays, p.FocusFactor, p.RequirePoints) { Today = time.TodayIn(p.TimeZone), IsSample = p.IsSample };
    }

    /// <summary>The project's key, or null.</summary>
    /// <param name="projectId">The project.</param>
    /// <param name="ct">Cancels the request.</param>
    public Task<string?> GetKeyAsync(Guid projectId, CancellationToken ct = default) =>
        db.Projects.Where(p => p.Id == projectId).Select(p => p.Key).FirstOrDefaultAsync(ct);

    /// <summary>Live custom fields in order.</summary>
    /// <param name="projectId">The project.</param>
    /// <param name="ct">Cancels the request.</param>
    public async Task<IReadOnlyList<CustomFieldInfo>> GetCustomFieldsAsync(Guid projectId, CancellationToken ct = default) =>
        await db.CustomFields.Where(f => f.ProjectId == projectId && f.DeletedAt == null).OrderBy(f => f.Position)
            .Select(f => new CustomFieldInfo(f.Id, f.Name, f.Type, f.Required, f.AppliesTo, f.Options)).ToListAsync(ct);

    /// <summary>True for 2–10 capitals/digits starting with a letter.</summary>
    /// <param name="key">Key to check.</param>
    public static bool IsValidKey(string key) => KeyPattern().IsMatch(key);

    /// <summary>"Mobile app" → MA, "Payments" → PAY; adds 2, 3 … until unused in this org (old keys count).</summary>
    /// <param name="db">The module database.</param>
    /// <param name="name">The project name.</param>
    /// <param name="ct">Cancels the request.</param>
    public static async Task<string> SuggestKeyAsync(ProjectsDbContext db, string name, CancellationToken ct)
    {
        var words = Regex.Split(name.ToUpperInvariant(), "[^A-Z0-9]+").Where(w => w.Length > 0 && char.IsLetter(w[0])).ToArray();
        var stem = words.Length switch
        {
            0 => "PRJ",
            1 => words[0][..Math.Min(3, words[0].Length)],
            _ => string.Concat(words.Take(4).Select(w => w[0])),
        };
        if (stem.Length < 2)
        {
            stem += "P";
        }

        var taken = (await db.Keys.Where(k => k.Key.StartsWith(stem)).Select(k => k.Key).ToListAsync(ct)).ToHashSet();
        var key = stem;
        for (var n = 2; taken.Contains(key); n++)
        {
            key = $"{stem}{n}";
        }

        return key;
    }

    /// <summary>Compiled key pattern (source-generated).</summary>
    [GeneratedRegex("^[A-Z][A-Z0-9]{1,9}$")]
    private static partial Regex KeyPattern();
}

/// <summary>Someone accepted an org invite: link the pending project seats that were invited by their email.</summary>
internal sealed class BindPendingMembers(ProjectsDbContext db) : IOutboxHandler<MemberJoined>
{
    /// <summary>Links pending seats with the new member's email to their user id.</summary>
    /// <param name="message">The event payload.</param>
    /// <param name="messageId">Outbox message id (used to skip replays).</param>
    /// <param name="ct">Cancels the request.</param>
    public async Task HandleAsync(MemberJoined message, Guid messageId, CancellationToken ct)
    {
        var pending = await db.Members.Where(m => m.UserId == null && m.Email == message.Email).ToListAsync(ct);
        foreach (var m in pending)
        {
            m.UserId = message.UserId;
            m.Name = message.Name;
        }

        await db.SaveChangesAsync(ct);
    }
}
