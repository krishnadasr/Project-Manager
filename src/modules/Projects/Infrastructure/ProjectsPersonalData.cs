using Microsoft.EntityFrameworkCore;
using Platform;

namespace Projects.Infrastructure;

/// <summary>Project seats and stars: exported, and removed on account deletion (project lead cleared).</summary>
internal sealed class ProjectsPersonalData(ProjectsDbContext db) : IPersonalData
{
    public string Section => "projects";

    public async Task<object> ExportAsync(Guid userId, CancellationToken ct) =>
        await (from m in db.Members.IgnoreQueryFilters()
               join p in db.Projects.IgnoreQueryFilters() on m.ProjectId equals p.Id
               where m.UserId == userId
               select new { project = p.Name, role = m.Role.ToString(), m.AddedAt }).ToListAsync(ct);

    public async Task EraseAsync(Guid userId, CancellationToken ct)
    {
        await db.Projects.IgnoreQueryFilters().Where(p => p.LeadUserId == userId).ExecuteUpdateAsync(s => s.SetProperty(p => p.LeadUserId, (Guid?)null), ct);
        await db.Members.IgnoreQueryFilters().Where(m => m.UserId == userId).ExecuteDeleteAsync(ct);
        await db.Stars.IgnoreQueryFilters().Where(s => s.UserId == userId).ExecuteDeleteAsync(ct);
    }
}
