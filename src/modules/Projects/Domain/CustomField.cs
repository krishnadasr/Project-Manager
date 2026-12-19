using System.Globalization;
using System.Text.Json;
using System.Text.Json.Nodes;
using Platform;

namespace Projects.Domain;

public enum CustomFieldType
{
    /// <summary>Free text (up to 500 characters).</summary>
    Text,
    /// <summary>A number.</summary>
    Number,
    /// <summary>A date (yyyy-MM-dd).</summary>
    Date,
    /// <summary>One of the options.</summary>
    SingleSelect,
    /// <summary>Any of the options.</summary>
    MultiSelect,
    /// <summary>A project member.</summary>
    User,
    /// <summary>Yes or no.</summary>
    Checkbox,
}

/// <summary>A project's custom ticket field (FR-3.6). Deleting hides it; ticket values stay, so a restore within 30 days brings them back.</summary>
public sealed class CustomField : IOrgScoped
{
    /// <summary>How long a deleted field can be restored.</summary>
    public static readonly TimeSpan RestoreFor = TimeSpan.FromDays(30);

    /// <summary>Field id; also the key of its value in a ticket's fields.</summary>
    public Guid Id { get; init; } = Guid.CreateVersion7();
    /// <summary>Org (tenant) that owns this row.</summary>
    public Guid OrgId { get; set; }
    /// <summary>The project.</summary>
    public Guid ProjectId { get; init; }
    /// <summary>Label shown on tickets.</summary>
    public required string Name { get; set; }
    /// <summary>Kind of value.</summary>
    public CustomFieldType Type { get; init; }
    /// <summary>Must be filled on create (for the types it applies to).</summary>
    public bool Required { get; set; }
    /// <summary>Ticket types it applies to (Story, Task, Bug, SubTask); empty = all.</summary>
    public List<string> AppliesTo { get; set; } = [];
    /// <summary>Choices for single and multi select.</summary>
    public List<string> Options { get; set; } = [];
    /// <summary>Order on the ticket.</summary>
    public int Position { get; set; }
    /// <summary>When it was created.</summary>
    public DateTimeOffset CreatedAt { get; init; } = DateTimeOffset.UtcNow;
    /// <summary>When it was deleted; null = live.</summary>
    public DateTimeOffset? DeletedAt { get; set; }
}

/// <summary>Checks one value against its field definition. Pure: the server runs it on every create and update.</summary>
public static class CustomFieldRules
{
    /// <summary>Longest text value.</summary>
    public const int MaxText = 500;

    /// <summary>True when the field shows on tickets of this type.</summary>
    /// <param name="appliesTo">The field's ticket types (empty = all).</param>
    /// <param name="ticketType">The ticket's type name.</param>
    public static bool Applies(IReadOnlyCollection<string> appliesTo, string ticketType) =>
        appliesTo.Count == 0 || appliesTo.Contains(ticketType, StringComparer.OrdinalIgnoreCase);

    /// <summary>True for null, "", [] and false (a required field needs more).</summary>
    /// <param name="v">The value.</param>
    public static bool IsEmpty(JsonNode? v) => v switch
    {
        null => true,
        JsonArray a => a.Count == 0,
        JsonValue s when s.GetValueKind() == JsonValueKind.String => string.IsNullOrWhiteSpace(s.GetValue<string>()),
        JsonValue b when b.GetValueKind() == JsonValueKind.False => true,
        _ => false,
    };

    /// <summary>Null when the value fits the field; else a message for the user. Null values always fit (they clear the field).</summary>
    /// <param name="type">The field type.</param>
    /// <param name="options">Its options (selects).</param>
    /// <param name="people">Project members (user fields).</param>
    /// <param name="v">The value.</param>
    public static string? Check(CustomFieldType type, IReadOnlyCollection<string> options, IReadOnlyCollection<Guid> people, JsonNode? v)
    {
        if (v is null)
        {
            return null;
        }

        string? Str() => v is JsonValue s && s.GetValueKind() == JsonValueKind.String ? s.GetValue<string>() : null;
        return type switch
        {
            CustomFieldType.Text => Str() is { Length: <= MaxText } ? null : $"Enter text up to {MaxText} characters.",
            CustomFieldType.Number => v is JsonValue n && n.GetValueKind() == JsonValueKind.Number ? null : "Enter a number.",
            CustomFieldType.Date => DateOnly.TryParseExact(Str(), "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out _) ? null : "Pick a date.",
            CustomFieldType.SingleSelect => Str() is { } o && options.Contains(o) ? null : "Pick one of the options.",
            CustomFieldType.MultiSelect => v is JsonArray a && a.All(x => x is JsonValue xv && xv.GetValueKind() == JsonValueKind.String && options.Contains(xv.GetValue<string>()))
                ? null : "Pick from the options.",
            CustomFieldType.User => Guid.TryParse(Str(), out var u) && people.Contains(u) ? null : "Pick a member of this project.",
            CustomFieldType.Checkbox => v.GetValueKind() is JsonValueKind.True or JsonValueKind.False ? null : "Use yes or no.",
            _ => "Unknown field type.",
        };
    }
}
