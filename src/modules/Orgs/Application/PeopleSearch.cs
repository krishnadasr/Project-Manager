using Microsoft.EntityFrameworkCore;
using Orgs.Infrastructure;
using Platform;

namespace Orgs.Application;

/// <summary>People search: names (typo-tolerant with pg_trgm, else prefix) and emails (prefix), this org only; guests only find people of their projects.</summary>
internal sealed class PeopleSearch(OrgsDbContext db) : ISearchSource
{
    /// <inheritdoc />
    public string Kind => "person";

    /// <inheritdoc />
    public async Task<IReadOnlyList<SearchHit>> SearchAsync(SearchRequest r, CancellationToken ct)
    {
        var (text, start, word) = (r.Text, r.Like + "%", "% " + r.Like + "%");
        var rows = db.Members.AsNoTracking().Where(m => m.DeactivatedAt == null);
        if (r.People is { } only)
        {
            var ids = only.ToArray();
            rows = rows.Where(m => ids.Contains(m.UserId));
        }

        rows = r.Trigram
            ? rows.Where(m => EF.Functions.ILike(m.Name, start) || EF.Functions.ILike(m.Name, word) || EF.Functions.ILike(m.Email, start) || EF.Functions.TrigramsSimilarity(m.Name, text) > 0.3)
            : rows.Where(m => EF.Functions.ILike(m.Name, start) || EF.Functions.ILike(m.Name, word) || EF.Functions.ILike(m.Email, start));
        var found = await rows.Select(m => new { m.UserId, m.Name, m.Email, m.JoinedAt }).Take(r.Limit * 2).ToListAsync(ct);
        return [.. found
            .Select(m => new SearchHit(Kind, m.UserId, m.Name, m.Email, null, m.UserId.ToString(), m.Name.StartsWith(text, StringComparison.OrdinalIgnoreCase) ? 2 : 1, m.JoinedAt))
            .OrderByDescending(h => h.Score).ThenBy(h => h.Title).Take(r.Limit)];
    }
}
