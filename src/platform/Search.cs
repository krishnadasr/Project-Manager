using System.Text.RegularExpressions;

namespace Platform;

/// <summary>
/// One global search (FR-11.1, FR-17.10), already permission-scoped by the caller: every source puts these limits in its own SQL.
/// </summary>
/// <param name="Text">What the user typed (trimmed, at most 100 characters).</param>
/// <param name="TsQuery">Prefix tsquery built from the words ("login:* &amp; bug:*"); empty when there are no words.</param>
/// <param name="Projects">Projects the user may see in this search (id → key): the only projects any source may return rows of.</param>
/// <param name="People">User ids the user may find in People; null = everyone in the org (not for guests).</param>
/// <param name="UserId">The current user (assigned-to-me ranks higher).</param>
/// <param name="From">Only items changed on or after this instant.</param>
/// <param name="To">Only items changed before this instant.</param>
/// <param name="Limit">Most hits per source.</param>
/// <param name="Trigram">True when pg_trgm is installed: names and keys are typo-tolerant, else prefix only.</param>
public sealed record SearchRequest(
    string Text, string TsQuery, IReadOnlyDictionary<Guid, string> Projects, IReadOnlyCollection<Guid>? People, Guid UserId,
    DateTimeOffset? From, DateTimeOffset? To, int Limit, bool Trigram)
{
    /// <summary>The text for LIKE patterns, with %, _ and \ escaped.</summary>
    public string Like { get; } = Text.Replace("\\", "\\\\").Replace("%", "\\%").Replace("_", "\\_");

    /// <summary>The project ids a source may return rows of.</summary>
    public Guid[] ProjectIds { get; } = [.. Projects.Keys];

    /// <summary>"PRJ-12" typed as the whole query: (key, number), else null.</summary>
    public (string Key, int Number)? ExactKey { get; } =
        Regex.Match(Text, @"^([A-Za-z][A-Za-z0-9]{0,9})-(\d{1,9})$") is { Success: true } m ? (m.Groups[1].Value.ToUpperInvariant(), int.Parse(m.Groups[2].Value)) : null;

    /// <summary>The words as a prefix tsquery: letters and digits only, so the user can't inject tsquery syntax.</summary>
    /// <param name="text">What the user typed.</param>
    public static string ToTsQuery(string text) =>
        string.Join(" & ", Regex.Matches(text.ToLowerInvariant(), @"[\p{L}\p{N}]+").Select(w => w.Value + ":*").Take(8));
}

/// <summary>One result.</summary>
/// <param name="Kind">ticket, project, person, comment or file.</param>
/// <param name="Id">The item's id.</param>
/// <param name="Title">Main line.</param>
/// <param name="Detail">Second line (key, project, snippet, folder).</param>
/// <param name="ProjectId">Its project, if any.</param>
/// <param name="Ref">Where it opens: a ticket key for tickets and comments, a user id for people, empty otherwise.</param>
/// <param name="Score">Rank within its kind (higher first).</param>
/// <param name="At">When it last changed.</param>
public sealed record SearchHit(string Kind, Guid Id, string Title, string? Detail, Guid? ProjectId, string? Ref, double Score, DateTimeOffset? At);

/// <summary>A module that can be searched. It filters by <see cref="SearchRequest.Projects"/> (and the org filter) in its SQL, never after.</summary>
public interface ISearchSource
{
    /// <summary>The kind of its hits.</summary>
    string Kind { get; }

    /// <summary>Matching items, best first.</summary>
    /// <param name="request">The scoped search.</param>
    /// <param name="ct">Cancels the search.</param>
    Task<IReadOnlyList<SearchHit>> SearchAsync(SearchRequest request, CancellationToken ct);
}

/// <summary>Search ranking helpers shared by the sources.</summary>
public static class SearchRank
{
    /// <summary>Recency and assigned-to-me boost on top of the text rank: up to ×2 for today, ×1.5 when assigned to me.</summary>
    /// <param name="rank">Text rank.</param>
    /// <param name="at">Last change.</param>
    /// <param name="now">Now.</param>
    /// <param name="mine">Assigned to the searching user.</param>
    public static double Boost(double rank, DateTimeOffset at, DateTimeOffset now, bool mine) =>
        rank * (1 + 1 / (1 + Math.Max(0, (now - at).TotalDays) / 30)) * (mine ? 1.5 : 1);
}
