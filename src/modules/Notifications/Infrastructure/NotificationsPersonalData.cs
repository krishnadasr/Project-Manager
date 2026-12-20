using Microsoft.EntityFrameworkCore;
using Platform;

namespace Notifications.Infrastructure;

/// <summary>The user's own notifications: exported, and deleted with the account.</summary>
internal sealed class NotificationsPersonalData(NotificationsDbContext db) : IPersonalData
{
    public string Section => "notifications";

    public async Task<object> ExportAsync(Guid userId, CancellationToken ct) =>
        await db.Notifications.IgnoreQueryFilters().Where(n => n.UserId == userId)
            .Select(n => new { kind = n.Kind.ToString(), n.TicketKey, n.TicketTitle, n.ActorName, n.Text, n.CreatedAt, n.ReadAt }).ToListAsync(ct);

    public async Task EraseAsync(Guid userId, CancellationToken ct)
    {
        await db.Notifications.IgnoreQueryFilters().Where(n => n.UserId == userId).ExecuteDeleteAsync(ct);
        await db.Settings.IgnoreQueryFilters().Where(s => s.UserId == userId).ExecuteDeleteAsync(ct);
    }
}
