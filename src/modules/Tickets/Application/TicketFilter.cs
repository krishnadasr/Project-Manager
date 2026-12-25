using System.Text.Json.Nodes;
using Microsoft.AspNetCore.WebUtilities;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Primitives;
using Projects.Domain;
using Tickets.Domain;
using Tickets.Infrastructure;

namespace Tickets.Application;

/// <summary>
/// The one filter model of board, list, table, calendar and timeline (FR-5.4, FR-11.2), read from the URL query the web app writes
/// (<c>features/board/ticket-filter.ts</c>). The project scope is always applied first, in SQL, by the caller.
/// status, assignee, type and label may repeat (status=a&amp;status=b): any of them matches. Keys: status (id, or a category: ToDo | InProgress | Done), assignee (id | none | me), type, priority, label, sprint (id | none | all | active), milestone (id | none), field (fieldId|value),
/// dueFrom, dueTo (yyyy-MM-dd), blocked=1, pr=1 (has an open pull request), q (title or key).
/// </summary>
public sealed record TicketFilter(IReadOnlyDictionary<string, StringValues> Values)
{
    /// <summary>Parses a URL query ("a=1&amp;b=2", with or without "?").</summary>
    /// <param name="query">The query.</param>
    public static TicketFilter Parse(string? query) => new(QueryHelpers.ParseQuery(query ?? ""));

    private string? Get(string key) => Values.TryGetValue(key, out var v) && !StringValues.IsNullOrEmpty(v) ? v.ToString() : null;

    /// <summary>Every value of a repeatable key.</summary>
    private List<string> All(string key) => Values.TryGetValue(key, out var v) ? v.OfType<string>().Where(s => s.Length > 0).ToList() : [];

    /// <summary>Applies the SQL-able parts. A bad value matches nothing (never an error, never a wider result).</summary>
    /// <param name="q">Tickets already limited to the projects the user can see.</param>
    /// <param name="db">Module database (open pull requests).</param>
    /// <param name="me">The current user (assignee=me).</param>
    /// <param name="active">Active sprint per project, used when no sprint is given (the board's default); a project without one shows everything.</param>
    /// <param name="categories">Status id → category of those projects.</param>
    public IQueryable<Ticket> Apply(IQueryable<Ticket> q, TicketsDbContext db, Guid me, IReadOnlyDictionary<Guid, Guid> active, IReadOnlyDictionary<Guid, StatusCategory> categories)
    {
        static Guid Id(string s) => Guid.TryParse(s, out var g) ? g : Guid.Empty;
        if (All("status") is { Count: > 0 } statuses)
        {
            var ids = statuses.Select(Id).Concat(categories.Where(c => statuses.Contains(c.Value.ToString())).Select(c => c.Key)).ToList();
            q = q.Where(t => ids.Contains(t.StatusId));
        }

        if (All("assignee") is { Count: > 0 } assignees)
        {
            var ids = assignees.Select(a => a == "me" ? me : Id(a)).ToList();
            var none = assignees.Contains("none");
            q = q.Where(t => t.AssigneeUserId == null ? none : ids.Contains(t.AssigneeUserId.Value));
        }

        if (All("type") is { Count: > 0 } types)
        {
            var wanted = types.Where(t => Enum.TryParse<TicketType>(t, out _)).Select(Enum.Parse<TicketType>).ToList();
            q = q.Where(t => wanted.Contains(t.Type));
        }

        if (Get("priority") is { } priority)
        {
            q = Enum.TryParse<Priority>(priority, out var p) ? q.Where(t => t.Priority == p) : q.Where(t => false);
        }

        if (All("label") is { Count: > 0 } labels)
        {
            q = q.Where(t => t.Labels.Any(l => labels.Contains(l)));
        }

        var sprint = Get("sprint");
        if (sprint is null or "active")
        {
            var sprints = active.Values.ToList();
            List<Guid> withSprint = sprint is null ? [.. active.Keys] : [];
            var others = sprint is null;
            q = q.Where(t => (t.SprintId != null && sprints.Contains(t.SprintId.Value)) || (others && !withSprint.Contains(t.ProjectId)));
        }
        else if (sprint != "all")
        {
            var id = Id(sprint);
            q = sprint == "none" ? q.Where(t => t.SprintId == null) : q.Where(t => t.SprintId == id);
        }

        if (Get("milestone") is { } m)
        {
            var id = Id(m);
            q = m == "none" ? q.Where(t => t.MilestoneId == null) : q.Where(t => t.MilestoneId == id);
        }

        if (DateOnly.TryParse(Get("dueFrom"), out var from))
        {
            q = q.Where(t => t.DueDate >= from);
        }

        if (DateOnly.TryParse(Get("dueTo"), out var to))
        {
            q = q.Where(t => t.DueDate <= to);
        }

        if (Get("blocked") == "1")
        {
            q = q.Where(t => t.BlockedReason != null);
        }

        if (Get("pr") == "1")
        {
            var open = db.GitPullRequests.Where(p => p.State == "open").Select(p => p.Id);
            q = q.Where(t => db.GitLinks.Any(l => l.TicketId == t.Id && l.Kind == "pr" && open.Contains(l.ItemId)));
        }

        if (Get("q") is { } text)
        {
            var like = "%" + text.Replace("\\", "\\\\").Replace("%", "\\%").Replace("_", "\\_") + "%";
            var number = int.TryParse(text.Split('-')[^1], out var n) ? n : -1;
            q = q.Where(t => EF.Functions.ILike(t.Title, like) || t.Number == number);
        }

        return q;
    }

    /// <summary>The custom-field part (values live in a JSON column): same rule as the web app's <c>matchesFilter</c>.</summary>
    /// <param name="fields">The ticket's stored custom values.</param>
    public bool MatchesField(string? fields)
    {
        var f = Get("field");
        var bar = f?.IndexOf('|') ?? -1;
        if (f is null || bar < 0)
        {
            return true;
        }

        var (id, want) = (f[..bar], f[(bar + 1)..]);
        var v = CustomValues.Read(fields)?[id];
        return want switch
        {
            "false" => v is null || (v is JsonValue fv && fv.TryGetValue<bool>(out var b) && !b),
            "true" => v is JsonValue tv && tv.TryGetValue<bool>(out var t) && t,
            _ => v is JsonArray arr ? arr.Any(x => x?.ToString() == want) : v?.ToString() == want,
        };
    }
}
