using Microsoft.EntityFrameworkCore;
using Notifications.Domain;
using Platform;

namespace Notifications.Infrastructure;

/// <summary>My Day's unread mentions: the signed-in user's own rows only.</summary>
internal sealed class UnreadMentions(NotificationsDbContext db, ICurrentUser me) : IUnreadMentions
{
    public async Task<IReadOnlyList<UnreadMention>> ForMeAsync(CancellationToken ct) =>
        await db.Notifications.Where(n => n.UserId == me.UserId && n.Kind == NotificationKind.Mention && n.InApp && n.ReadAt == null)
            .OrderByDescending(n => n.CreatedAt).Take(50)
            .Select(n => new UnreadMention(n.Id, n.TicketId, n.TicketKey, n.TicketTitle, n.ActorName, n.Text, n.CreatedAt))
            .ToListAsync(ct);
}
