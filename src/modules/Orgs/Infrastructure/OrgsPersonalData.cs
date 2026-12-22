using Microsoft.EntityFrameworkCore;
using Platform;

namespace Orgs.Infrastructure;

/// <summary>Memberships, profile, leave and audit entries: exported. On account deletion everything but the audit log goes; its entries hold ids only, so no name is left.</summary>
internal sealed class OrgsPersonalData(OrgsDbContext db) : IPersonalData
{
    public string Section => "memberships";

    public async Task<object> ExportAsync(Guid userId, CancellationToken ct) =>
        await (from m in db.Members.IgnoreQueryFilters()
               join o in db.Orgs.IgnoreQueryFilters() on m.OrgId equals o.Id
               where m.UserId == userId
               select new { org = o.Name, m.Name, m.Email, role = m.Role.ToString(), m.JoinedAt, m.Title, m.Skills, m.WeeklyHours,
                   timeOff = db.TimeOff.IgnoreQueryFilters().Where(t => t.UserId == userId && t.OrgId == m.OrgId).Select(t => new { t.StartDate, t.EndDate, t.HalfDay, t.Reason }).ToList(),
                   auditLog = db.Audit.IgnoreQueryFilters().Where(a => a.ActorUserId == userId && a.OrgId == m.OrgId).Select(a => new { a.At, a.Action, a.Ip, a.UserAgent }).ToList(),
               }).ToListAsync(ct);

    public async Task EraseAsync(Guid userId, CancellationToken ct)
    {
        await db.Members.IgnoreQueryFilters().Where(m => m.ReportsToUserId == userId).ExecuteUpdateAsync(s => s.SetProperty(m => m.ReportsToUserId, (Guid?)null), ct);
        await db.Teams.IgnoreQueryFilters().Where(t => t.LeadUserId == userId).ExecuteUpdateAsync(s => s.SetProperty(t => t.LeadUserId, (Guid?)null), ct);
        await db.TeamMembers.IgnoreQueryFilters().Where(t => t.UserId == userId).ExecuteDeleteAsync(ct);
        await db.TimeOff.IgnoreQueryFilters().Where(t => t.UserId == userId).ExecuteDeleteAsync(ct);
        await db.Members.IgnoreQueryFilters().Where(m => m.UserId == userId).ExecuteDeleteAsync(ct);
    }
}
