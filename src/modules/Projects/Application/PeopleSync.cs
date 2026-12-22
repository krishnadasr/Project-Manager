using Microsoft.EntityFrameworkCore;
using Orgs.Domain;
using Platform;
using Projects.Domain;
using Projects.Infrastructure;

namespace Projects.Application;

/// <summary>Someone's place in a project, for the deactivation wizard.</summary>
/// <param name="ProjectId">The project.</param>
/// <param name="Key">Project key.</param>
/// <param name="Name">Project name.</param>
/// <param name="Role">Their role; null when they only have tickets there.</param>
/// <param name="OnlyManager">No other active Project Manager.</param>
/// <param name="Others">Active people who can take over.</param>
public sealed record Seat(Guid ProjectId, string Key, string Name, ProjectRole? Role, bool OnlyManager, IReadOnlyList<PersonInfo> Others);

/// <summary>Keeps project seats in step with the org: new names, and the calendar of projects that inherit it.</summary>
internal sealed class OrgSync(ProjectsDbContext db) : IOutboxHandler<MemberRenamed>, IOutboxHandler<OrgCalendarChanged>
{
    /// <summary>Copies the new name to the person's seats.</summary>
    public Task HandleAsync(MemberRenamed m, Guid messageId, CancellationToken ct) =>
        db.Members.Where(x => x.UserId == m.UserId).ExecuteUpdateAsync(s => s.SetProperty(x => x.Name, m.Name), ct);

    /// <summary>Copies the org calendar to projects that inherit it. A project's own time zone stays when it was changed.</summary>
    public async Task HandleAsync(OrgCalendarChanged m, Guid messageId, CancellationToken ct)
    {
        foreach (var p in await db.Projects.Where(p => p.InheritCalendar).ToListAsync(ct))
        {
            (p.WorkingDays, p.Holidays) = ([.. m.WorkingDays], [.. m.Holidays]);
            p.TimeZone = p.TimeZone == m.OldTimeZone ? m.TimeZone : p.TimeZone;
        }

        await db.SaveChangesAsync(ct);
    }
}

/// <summary>Project settings, workflow, seats and custom fields for the JSON export.</summary>
internal sealed class ProjectsExport(ProjectsDbContext db) : IProjectExportPart
{
    /// <inheritdoc />
    public string Section => "project";

    /// <inheritdoc />
    public async Task<object> ExportAsync(Guid projectId, CancellationToken ct) => new
    {
        Settings = await db.Projects.AsNoTracking().FirstAsync(p => p.Id == projectId, ct),
        Statuses = await db.Statuses.AsNoTracking().Where(s => s.ProjectId == projectId).OrderBy(s => s.Position).ToListAsync(ct),
        Members = await db.Members.Where(m => m.ProjectId == projectId).Select(m => new { m.UserId, m.Name, m.Email, m.Role }).ToListAsync(ct),
        CustomFields = await db.CustomFields.AsNoTracking().Where(f => f.ProjectId == projectId).OrderBy(f => f.Position).ToListAsync(ct),
    };
}
