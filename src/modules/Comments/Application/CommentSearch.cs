using Comments.Infrastructure;
using Microsoft.EntityFrameworkCore;
using NpgsqlTypes;
using Platform;
using Tickets.Application;

namespace Comments.Application;

/// <summary>Comment search (FR-11.1, weight C): live comments of the projects in scope only; deleted comments drop out at once.</summary>
internal sealed class CommentSearch(CommentsDbContext db, ITicketsApi tickets) : ISearchSource
{
    /// <summary>Generated tsvector column of the body.</summary>
    public const string Column = "Search";

    /// <inheritdoc />
    public string Kind => "comment";

    /// <inheritdoc />
    public async Task<IReadOnlyList<SearchHit>> SearchAsync(SearchRequest r, CancellationToken ct)
    {
        if (r.TsQuery.Length == 0)
        {
            return [];
        }

        var ids = r.ProjectIds;
        var rows = db.Comments.Where(c => c.DeletedAt == null && ids.Contains(c.ProjectId)
            && EF.Property<NpgsqlTsVector>(c, Column).Matches(EF.Functions.ToTsQuery("english", r.TsQuery)));
        if (r.From is { } from)
        {
            rows = rows.Where(c => c.CreatedAt >= from);
        }

        if (r.To is { } to)
        {
            rows = rows.Where(c => c.CreatedAt < to);
        }

        var found = await rows
            .Select(c => new { c.Id, c.ProjectId, c.TicketId, c.Body, c.AuthorName, c.CreatedAt, Rank = EF.Property<NpgsqlTsVector>(c, Column).Rank(EF.Functions.ToTsQuery("english", r.TsQuery)) })
            .OrderByDescending(x => x.Rank).ThenByDescending(x => x.CreatedAt).Take(r.Limit).ToListAsync(ct);
        var refs = (await tickets.GetManyAsync([.. found.Select(f => f.TicketId).Distinct()], ct)).ToDictionary(t => t.Id);
        return [.. found.Where(f => refs.ContainsKey(f.TicketId)).Select(f =>
        {
            var key = $"{r.Projects[f.ProjectId]}-{refs[f.TicketId].Number}";
            var snippet = f.Body.Length > 140 ? f.Body[..140] + "…" : f.Body;
            return new SearchHit(Kind, f.Id, $"{key} {refs[f.TicketId].Title}", $"{f.AuthorName}: {snippet}", f.ProjectId, key, f.Rank * 0.4, f.CreatedAt);
        })];
    }
}
