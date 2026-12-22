using System.Globalization;
using System.Text.Json.Nodes;
using Orgs.Application;
using Platform;
using Projects.Application;
using Projects.Domain;
using Tickets.Domain;

namespace Tickets.Application;

/// <summary>A problem in the file.</summary>
/// <param name="Row">Row number in the file (the header is row 1).</param>
/// <param name="Message">What is wrong.</param>
public sealed record RowNote(int Row, string Message);

/// <summary>A field a column can go to.</summary>
/// <param name="Key">Field key.</param>
/// <param name="Label">Shown name.</param>
public sealed record ImportField(string Key, string Label);

/// <summary>A row that can be imported (number, project and reporter are set on import).</summary>
/// <param name="Row">Row number in the file.</param>
/// <param name="Ticket">The ticket.</param>
public sealed record ReadyRow(int Row, Ticket Ticket);

/// <summary>What the file would do.</summary>
/// <param name="Headers">Column headers.</param>
/// <param name="Mapping">Field key per column; null = ignored.</param>
/// <param name="Total">Rows without the header.</param>
/// <param name="Ready">Rows that import.</param>
/// <param name="Errors">Rows that don't, with the reason.</param>
/// <param name="Warnings">Rows that import with something left out.</param>
public sealed record ImportResult(string[] Headers, string?[] Mapping, int Total, List<ReadyRow> Ready, List<RowNote> Errors, List<RowNote> Warnings);

/// <summary>Reads tickets from CSV text (FR-12.3). Pure: the preview and the import run the same code.</summary>
/// <param name="statuses">The project's statuses in board order.</param>
/// <param name="people">Active people of the project.</param>
/// <param name="members">Org members (emails).</param>
/// <param name="fields">The project's custom fields.</param>
public sealed class TicketImport(IReadOnlyList<StatusInfo> statuses, IReadOnlyList<PersonInfo> people, IReadOnlyList<MemberInfo> members, IReadOnlyList<CustomFieldInfo> fields)
{
    /// <summary>Most rows in one file.</summary>
    public const int MaxRows = 5000;

    private const string Custom = "field:";

    /// <summary>Column names other tools use, per field.</summary>
    private static readonly Dictionary<string, string[]> Known = new()
    {
        ["title"] = ["title", "summary", "name", "subject"],
        ["type"] = ["type", "issue type", "issuetype", "tracker"],
        ["status"] = ["status", "state"],
        ["assignee"] = ["assignee", "assigned to", "owner"],
        ["priority"] = ["priority"],
        ["points"] = ["points", "story points", "custom field (story points)", "estimate"],
        ["hours"] = ["hours", "estimated hours", "original estimate (hours)"],
        ["labels"] = ["labels", "label", "tags"],
        ["startDate"] = ["start", "start date"],
        ["dueDate"] = ["due", "due date", "deadline"],
        ["description"] = ["description", "details", "body"],
    };

    /// <summary>Date formats that can't be misread; 03/04/2026 is not one of them.</summary>
    private static readonly string[] DateFormats = ["yyyy-MM-dd", "yyyy/MM/dd", "d MMM yyyy", "d-MMM-yyyy", "d/MMM/yyyy", "d/MMM/yy", "d-MMM-yy", "MMM d, yyyy"];

    /// <summary>Every field a column can go to.</summary>
    public IReadOnlyList<ImportField> Fields { get; } =
    [
        new("title", "Title"), new("type", "Type"), new("status", "Status"), new("assignee", "Assignee (email or name)"), new("priority", "Priority"), new("points", "Points"),
        new("hours", "Hours"), new("labels", "Labels"), new("startDate", "Start date"), new("dueDate", "Due date"), new("description", "Description"),
        .. fields.Select(f => new ImportField(Custom + f.Id, f.Name)),
    ];

    /// <summary>Field per header: what was saved from the last import, else the known names.</summary>
    /// <param name="headers">The file's headers.</param>
    /// <param name="saved">Header → field of the last import.</param>
    public string?[] Suggest(string[] headers, IReadOnlyDictionary<string, string?>? saved) => [.. headers.Select(h =>
    {
        var name = h.Trim();
        return saved is not null && saved.TryGetValue(name, out var s) && (s is null || Fields.Any(f => f.Key == s)) ? s
            : Known.FirstOrDefault(k => k.Value.Contains(name.ToLowerInvariant())).Key
            ?? fields.Where(f => f.Name.Equals(name, StringComparison.OrdinalIgnoreCase)).Select(f => Custom + f.Id).FirstOrDefault();
    })];

    /// <summary>Checks every row.</summary>
    /// <param name="rows">Parsed CSV, header first.</param>
    /// <param name="mapping">Field per column.</param>
    public ImportResult Read(List<string[]> rows, string?[] mapping)
    {
        var result = new ImportResult(rows[0], mapping, rows.Count - 1, [], [], []);
        for (var i = 1; i < rows.Count; i++)
        {
            var (errors, warnings) = (new List<string>(), new List<string>());
            var ticket = One(rows[i], mapping, errors, warnings);
            result.Warnings.AddRange(warnings.Select(w => new RowNote(i + 1, w)));
            if (errors.Count > 0)
            {
                result.Errors.Add(new RowNote(i + 1, string.Join(" ", errors)));
            }
            else
            {
                result.Ready.Add(new ReadyRow(i + 1, ticket));
            }
        }

        return result;
    }

    private Ticket One(string[] row, string?[] mapping, List<string> errors, List<string> warnings)
    {
        // Several columns may feed one field (Jira repeats "Labels").
        List<string> All(string key) => [.. mapping.Select((m, i) => m == key && i < row.Length ? Csv.Unescape(row[i].Trim()) : "").Where(v => v.Length > 0)];
        string? Get(string key) => All(key).FirstOrDefault();

        var title = Get("title") ?? "";
        if (title.Length is 0 or > 200)
        {
            errors.Add(title.Length == 0 ? "Missing title." : "Title is over 200 characters.");
        }

        var type = TicketType.Task;
        if (Get("type") is { } typeText && !Enum.TryParse(typeText.Replace("-", "").Replace(" ", ""), ignoreCase: true, out type))
        {
            (type, _) = (TicketType.Task, 0);
            warnings.Add($"Unknown type \"{typeText}\": imported as Task.");
        }

        if (!Enum.IsDefined(type) || type == TicketType.SubTask)
        {
            type = TicketType.Task; // a sub-task needs a parent, which a CSV row doesn't name
            warnings.Add("Imported as Task: sub-tasks need a parent.");
        }

        var status = statuses[0];
        if (Get("status") is { } statusText)
        {
            status = statuses.FirstOrDefault(s => s.Name.Equals(statusText, StringComparison.OrdinalIgnoreCase)) ?? status;
            if (!status.Name.Equals(statusText, StringComparison.OrdinalIgnoreCase))
            {
                warnings.Add($"Unknown status \"{statusText}\": imported as {status.Name}.");
            }
        }

        var priority = Priority.Medium;
        if (Get("priority") is { } p && !(Enum.TryParse(p, ignoreCase: true, out priority) && Enum.IsDefined(priority)))
        {
            priority = p.ToLowerInvariant() switch { "highest" or "critical" or "blocker" => Priority.Urgent, "major" => Priority.High, "minor" or "lowest" or "trivial" => Priority.Low, _ => Priority.Medium };
        }

        Guid? assignee = null;
        if (Get("assignee") is { } a)
        {
            assignee = Person(a);
            if (assignee is null)
            {
                warnings.Add($"Unknown assignee \"{a}\": left unassigned.");
            }
        }

        var description = Get("description");
        if (description?.Length > 20000)
        {
            errors.Add("Description is over 20,000 characters.");
        }

        var custom = new JsonObject();
        foreach (var f in fields.Where(f => CustomFieldRules.Applies(f.AppliesTo, type.ToString())))
        {
            if (Get(Custom + f.Id) is { } v)
            {
                custom[f.Id.ToString()] = Value(f, v);
            }
        }

        var applied = CustomValues.Apply(fields, type, custom, null, [.. people.Select(x => x.UserId)], creating: true);
        if (applied.Error is { } error)
        {
            errors.Add(error);
        }

        return new Ticket
        {
            Title = title, Type = type, StatusId = status.Id, Priority = priority, AssigneeUserId = assignee, Description = description, Fields = applied.Json,
            Points = Number(Get("points"), "Points", 1000, errors), Hours = Number(Get("hours"), "Hours", 10000, errors),
            StartDate = Date(Get("startDate"), "Start date", errors), DueDate = Date(Get("dueDate"), "Due date", errors),
            Labels = [.. All("labels").SelectMany(l => l.Split([',', ';'])).Select(l => l.Trim().ToLowerInvariant()).Where(l => l.Length is > 0 and <= 40).Distinct().Take(20)],
        };
    }

    private Guid? Person(string text)
    {
        var byEmail = members.FirstOrDefault(m => m.Email.Equals(text, StringComparison.OrdinalIgnoreCase))?.UserId;
        if (byEmail is not null)
        {
            return people.Any(p => p.UserId == byEmail) ? byEmail : null;
        }

        // Two people with the same name: nobody is guessed.
        var byName = people.Where(p => p.Name.Equals(text, StringComparison.OrdinalIgnoreCase)).Take(2).ToList();
        return byName.Count == 1 ? byName[0].UserId : null;
    }

    private static decimal? Number(string? text, string name, decimal max, List<string> errors)
    {
        if (text is null)
        {
            return null;
        }

        if (decimal.TryParse(text, NumberStyles.Number, CultureInfo.InvariantCulture, out var n) && n >= 0 && n <= max)
        {
            return n;
        }

        errors.Add($"{name}: \"{text}\" is not a number from 0 to {max}.");
        return null;
    }

    private static DateOnly? Date(string? text, string name, List<string> errors)
    {
        if (text is null)
        {
            return null;
        }

        if (ParseDate(text) is { } d)
        {
            return d;
        }

        errors.Add($"{name}: \"{text}\" is not understood. Use YYYY-MM-DD.");
        return null;
    }

    /// <summary>A date, also with a time after it ("16/Dec/26 10:12 PM", "2026-12-16T10:12").</summary>
    private static DateOnly? ParseDate(string text) =>
        DateFormats.SelectMany(f => new[] { text, text.Split(' ', 'T')[0] }.Select(t => (f, t)))
            .Select(x => DateOnly.TryParseExact(x.t, x.f, CultureInfo.InvariantCulture, DateTimeStyles.None, out var d) ? d : (DateOnly?)null).FirstOrDefault(d => d is not null);

    /// <summary>A cell as the custom field's JSON value; a wrong one is passed on as text, so the field's own rule explains it.</summary>
    private JsonNode? Value(CustomFieldInfo f, string v) => f.Type switch
    {
        CustomFieldType.Number when decimal.TryParse(v, NumberStyles.Number, CultureInfo.InvariantCulture, out var n) => JsonValue.Create(n),
        CustomFieldType.Date => ParseDate(v)?.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture) ?? v,
        CustomFieldType.SingleSelect => f.Options.FirstOrDefault(o => o.Equals(v, StringComparison.OrdinalIgnoreCase)) ?? v,
        CustomFieldType.MultiSelect => new JsonArray([.. v.Split([',', ';'], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).Select(x => (JsonNode?)(f.Options.FirstOrDefault(o => o.Equals(x, StringComparison.OrdinalIgnoreCase)) ?? x))]),
        CustomFieldType.User => Person(v)?.ToString() ?? v,
        CustomFieldType.Checkbox => v.ToLowerInvariant() switch { "yes" or "true" or "1" or "x" => true, "no" or "false" or "0" => false, _ => v },
        _ => v,
    };
}
