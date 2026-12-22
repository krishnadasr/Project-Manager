using Files.Infrastructure;
using Microsoft.EntityFrameworkCore;
using NpgsqlTypes;
using Platform;

namespace Files;

/// <summary>File-name search (FR-17.10): confirmed, live Drive files of the projects in scope (a SQL condition), never file contents.</summary>
internal sealed class FileSearch(FilesDbContext db) : ISearchSource
{
    /// <summary>Generated tsvector of the name ('simple': "payment-flow.pdf" → payment, flow, pdf).</summary>
    public const string Column = "Search";

    /// <inheritdoc />
    public string Kind => "file";

    /// <inheritdoc />
    public async Task<IReadOnlyList<SearchHit>> SearchAsync(SearchRequest r, CancellationToken ct)
    {
        if (r.TsQuery.Length == 0)
        {
            return [];
        }

        var ids = r.ProjectIds;
        var rows = db.Files.Where(f => f.ConfirmedAt != null && f.DeletedAt == null && ids.Contains(f.ProjectId)
            && EF.Property<NpgsqlTsVector>(f, Column).Matches(EF.Functions.ToTsQuery("simple", r.TsQuery)));
        if (r.From is { } from)
        {
            rows = rows.Where(f => f.CreatedAt >= from);
        }

        if (r.To is { } to)
        {
            rows = rows.Where(f => f.CreatedAt < to);
        }

        var found = await rows
            .Select(f => new { f.Id, f.Name, f.ProjectId, f.CreatedAt, Rank = EF.Property<NpgsqlTsVector>(f, Column).Rank(EF.Functions.ToTsQuery("simple", r.TsQuery)) })
            .OrderByDescending(x => x.Rank).ThenByDescending(x => x.CreatedAt).Take(r.Limit).ToListAsync(ct);
        return [.. found.Select(f => new SearchHit(Kind, f.Id, f.Name, $"Drive · {r.Projects[f.ProjectId]}", f.ProjectId, null, f.Rank, f.CreatedAt))];
    }
}
