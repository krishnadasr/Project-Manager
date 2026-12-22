using Microsoft.EntityFrameworkCore;
using NpgsqlTypes;
using Platform;
using Projects.Application;
using Tickets.Infrastructure;

namespace Tickets.Application;

/// <summary>
/// Ticket search (FR-11.1): exact key first, then title matches, then description-only matches; recent and assigned-to-me rank higher.
/// The project scope is a SQL condition (<c>project_id = ANY(…)</c>) next to the org filter. Private to-dos are a separate table and never searched.
/// </summary>
internal sealed class TicketSearch(TicketsDbContext db, IProjectsApi projects, TimeProvider time) : ISearchSource
{
    /// <summary>Weighted tsvector column: title A, description B (generated, so it is never out of date).</summary>
    public const string Column = "Search";

    /// <inheritdoc />
    public string Kind => "ticket";

    /// <inheritdoc />
    public async Task<IReadOnlyList<SearchHit>> SearchAsync(SearchRequest r, CancellationToken ct)
    {
        var ids = r.ProjectIds;
        var hits = new List<SearchHit>();
        if (r.ExactKey is { } k && await projects.FindByKeyAsync(k.Key, ct) is { } pid && ids.Contains(pid))
        {
            var exact = await db.Tickets.Where(t => t.ProjectId == pid && t.Number == k.Number)
                .Select(t => new { t.Id, t.Title, t.UpdatedAt }).FirstOrDefaultAsync(ct);
            if (exact is not null)
            {
                hits.Add(new SearchHit(Kind, exact.Id, exact.Title, $"{r.Projects[pid]}-{k.Number}", pid, $"{r.Projects[pid]}-{k.Number}", 1000, exact.UpdatedAt));
            }
        }

        if (r.TsQuery.Length == 0)
        {
            return hits;
        }

        var rows = db.Tickets.Where(t => ids.Contains(t.ProjectId) && EF.Property<NpgsqlTsVector>(t, Column).Matches(EF.Functions.ToTsQuery("english", r.TsQuery)));
        if (r.From is { } from)
        {
            rows = rows.Where(t => t.UpdatedAt >= from);
        }

        if (r.To is { } to)
        {
            rows = rows.Where(t => t.UpdatedAt < to);
        }

        var found = await rows
            .Select(t => new
            {
                t.Id, t.ProjectId, t.Number, t.Title, t.AssigneeUserId, t.UpdatedAt,
                InTitle = EF.Functions.ToTsVector("english", t.Title).Matches(EF.Functions.ToTsQuery("english", r.TsQuery)),
                Rank = EF.Property<NpgsqlTsVector>(t, Column).Rank(EF.Functions.ToTsQuery("english", r.TsQuery)),
            })
            .OrderByDescending(x => x.InTitle).ThenByDescending(x => x.Rank).ThenByDescending(x => x.UpdatedAt)
            .Take(r.Limit * 3).ToListAsync(ct);

        var now = time.GetUtcNow();
        hits.AddRange(found.Where(x => hits.All(h => h.Id != x.Id))
            .Select(x => new SearchHit(Kind, x.Id, x.Title, $"{r.Projects[x.ProjectId]}-{x.Number}", x.ProjectId, $"{r.Projects[x.ProjectId]}-{x.Number}",
                (x.InTitle ? 10 : 0) + SearchRank.Boost(x.Rank, x.UpdatedAt, now, x.AssigneeUserId == r.UserId), x.UpdatedAt)));
        return [.. hits.OrderByDescending(h => h.Score).Take(r.Limit)];
    }
}
