using Microsoft.EntityFrameworkCore;
using Platform;

namespace Orgs.Infrastructure;

/// <summary>Memberships: exported, and removed on account deletion (manager lines to the user are cleared).</summary>
internal sealed class OrgsPersonalData(OrgsDbContext db) : IPersonalData
{
    public string Section => "memberships";

    public async Task<object> ExportAsync(Guid userId, CancellationToken ct) =>
        await (from m in db.Members.IgnoreQueryFilters()
               join o in db.Orgs.IgnoreQueryFilters() on m.OrgId equals o.Id
               where m.UserId == userId
               select new { org = o.Name, m.Name, m.Email, role = m.Role.ToString(), m.JoinedAt }).ToListAsync(ct);

    public async Task EraseAsync(Guid userId, CancellationToken ct)
    {
        await db.Members.IgnoreQueryFilters().Where(m => m.ReportsToUserId == userId).ExecuteUpdateAsync(s => s.SetProperty(m => m.ReportsToUserId, (Guid?)null), ct);
        await db.Members.IgnoreQueryFilters().Where(m => m.UserId == userId).ExecuteDeleteAsync(ct);
    }
}
