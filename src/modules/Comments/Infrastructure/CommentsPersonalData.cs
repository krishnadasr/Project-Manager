using Microsoft.EntityFrameworkCore;
using Platform;

namespace Comments.Infrastructure;

/// <summary>Comments the user wrote. On deletion the text stays with the org's ticket; the author name is replaced.</summary>
internal sealed class CommentsPersonalData(CommentsDbContext db) : IPersonalData
{
    public string Section => "comments";

    public async Task<object> ExportAsync(Guid userId, CancellationToken ct) =>
        await db.Comments.IgnoreQueryFilters().Where(c => c.AuthorUserId == userId && c.DeletedAt == null)
            .Select(c => new { c.TicketId, c.Body, c.CreatedAt, c.EditedAt }).ToListAsync(ct);

    public Task EraseAsync(Guid userId, CancellationToken ct) =>
        db.Comments.IgnoreQueryFilters().Where(c => c.AuthorUserId == userId).ExecuteUpdateAsync(s => s.SetProperty(c => c.AuthorName, PersonalData.DeletedName), ct);
}
