using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Platform;
using Projects.Domain;
using Projects.Infrastructure;

namespace Projects.Endpoints;

/// <summary>
/// GET /api/search (FR-11.1, 11.3, 17.10). Works out which projects the user may see (the same rule as every project page) and hands that set
/// to each module's <see cref="ISearchSource"/>, which puts it in its SQL. Archived projects only with <c>archived=true</c>.
/// </summary>
public static partial class SearchEndpoints
{
    private static readonly string[] Order = ["ticket", "project", "person", "comment", "file"];
    private static bool? _trigram;

    /// <summary>Maps the route.</summary>
    /// <param name="app">The route builder.</param>
    public static void MapSearchEndpoints(this IEndpointRouteBuilder app) =>
        app.MapGet("/api/search", Search).AddEndpointFilter(async (ctx, next) =>
            ctx.HttpContext.RequestServices.GetService(typeof(ICurrentUser)) is ICurrentUser { IsAuthenticated: true }
                ? await next(ctx)
                : Results.Problem(statusCode: 401, title: "Sign in first."));

    /// <summary>Results grouped by kind, best first.</summary>
    private static async Task<IResult> Search(
        string? q, string? types, Guid? projectId, DateTimeOffset? from, DateTimeOffset? to, bool? archived, int? limit,
        ProjectsDbContext db, ICurrentUser me, IEnumerable<ISearchSource> sources, ILoggerFactory logs, TimeProvider time, CancellationToken ct)
    {
        var text = (q ?? "").Trim();
        text = text.Length > 100 ? text[..100] : text;
        if (text.Length == 0 || await me.GetOrgRoleAsync(ct) is not { } role)
        {
            return Results.Ok(new { query = text, groups = Array.Empty<object>() });
        }

        // Same rule as ProjectAccess: Owner/Admin all, members their projects, Members org-visible ones, Guests only invited ones.
        var userId = me.UserId;
        var myRoles = await db.Members.Where(m => m.UserId == userId).ToDictionaryAsync(m => m.ProjectId, m => m.Role, ct);
        var withArchived = archived == true;
        var visible = (await db.Projects.AsNoTracking().Where(p => withArchived || p.ArchivedAt == null)
                .Select(p => new { p.Id, p.Key, p.Visibility, p.ArchivedAt }).ToListAsync(ct))
            .Where(p => Permissions.ForProject(role, myRoles.TryGetValue(p.Id, out var r) ? r : null, p.Visibility == Visibility.Org, p.ArchivedAt != null).Count > 0)
            .Where(p => projectId is null || p.Id == projectId)
            .ToDictionary(p => p.Id, p => p.Key);

        IReadOnlyCollection<Guid>? people = null;
        if (role == OrgRole.Guest)
        {
            var ids = visible.Keys.ToList();
            people = await db.Members.Where(m => ids.Contains(m.ProjectId) && m.UserId != null).Select(m => m.UserId!.Value).Distinct().ToListAsync(ct);
        }

        _trigram ??= await TrigramAsync(db, logs.CreateLogger("Search"), ct);
        var want = (types ?? "").Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var request = new SearchRequest(text, SearchRequest.ToTsQuery(text), visible, people, userId, from, to, Math.Clamp(limit ?? 5, 1, 50), _trigram.Value);
        var groups = new List<object>();
        foreach (var source in sources.Where(s => want.Count == 0 || want.Contains(s.Kind)).OrderBy(s => Array.IndexOf(Order, s.Kind)))
        {
            // Sequential on purpose: some sources share this request's DbContext.
            var hits = await source.SearchAsync(request, ct);
            if (hits.Count > 0)
            {
                groups.Add(new { kind = source.Kind, hits });
            }
        }

        return Results.Ok(new { query = text, trigram = _trigram, groups });
    }

    private static async Task<bool> TrigramAsync(ProjectsDbContext db, ILogger log, CancellationToken ct)
    {
        var on = await db.Database.SqlQuery<bool>($"SELECT EXISTS (SELECT 1 FROM pg_extension WHERE extname = 'pg_trgm') AS \"Value\"").SingleAsync(ct);
        if (!on)
        {
            LogNoTrigram(log);
        }

        return on;
    }

    [LoggerMessage(LogLevel.Warning, "pg_trgm is not installed: search falls back to prefix matching for names and keys (owner action: allow PG_TRGM in azure.extensions)")]
    private static partial void LogNoTrigram(ILogger log);
}

/// <summary>Project search: name, key and description; typo-tolerant names with pg_trgm, else prefix. Only projects in scope.</summary>
internal sealed class ProjectSearch(ProjectsDbContext db) : ISearchSource
{
    /// <inheritdoc />
    public string Kind => "project";

    /// <inheritdoc />
    public async Task<IReadOnlyList<SearchHit>> SearchAsync(SearchRequest r, CancellationToken ct)
    {
        var ids = r.ProjectIds;
        var (text, start, word, key) = (r.Text, r.Like + "%", "% " + r.Like + "%", r.Text.ToUpperInvariant());
        var rows = db.Projects.AsNoTracking().Where(p => ids.Contains(p.Id));
        rows = r.Trigram
            ? rows.Where(p => p.Key == key || EF.Functions.ILike(p.Name, start) || EF.Functions.ILike(p.Name, word) || EF.Functions.TrigramsSimilarity(p.Name, text) > 0.3)
            : rows.Where(p => p.Key == key || EF.Functions.ILike(p.Name, start) || EF.Functions.ILike(p.Name, word));
        var found = await rows.Select(p => new { p.Id, p.Name, p.Key, p.ArchivedAt, p.CreatedAt }).Take(r.Limit * 2).ToListAsync(ct);
        return [.. found
            .Select(p => new SearchHit(Kind, p.Id, p.Name, p.ArchivedAt is null ? p.Key : $"{p.Key} · archived", p.Id, p.Key,
                p.Key == key ? 3 : p.Name.StartsWith(text, StringComparison.OrdinalIgnoreCase) ? 2 : 1, p.CreatedAt))
            .OrderByDescending(h => h.Score).ThenBy(h => h.Title).Take(r.Limit)];
    }
}
