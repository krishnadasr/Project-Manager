using System.Text.Json;
using System.Text.Json.Nodes;
using Projects.Application;
using Projects.Domain;
using Tickets.Domain;

namespace Tickets.Application;

/// <summary>Custom field values on a ticket: a JSON object, field id → value, checked against the project's live definitions.</summary>
public static class CustomValues
{
    /// <summary>Result of <see cref="Apply"/>: the new JSON (null = none), or an error for the user.</summary>
    /// <param name="Json">New stored JSON.</param>
    /// <param name="Error">What is wrong; null when fine.</param>
    /// <param name="Changes">Activity entries, one per changed field.</param>
    public sealed record Outcome(string? Json, string? Error, List<FieldChange> Changes);

    /// <summary>
    /// Merges the sent values into the stored ones. Unknown or non-applying fields, wrong values and cleared required fields are errors;
    /// on create every applying required field must be filled. Values of deleted fields are kept (restore brings them back).
    /// </summary>
    /// <param name="defs">The project's live fields.</param>
    /// <param name="ticketType">The ticket's type.</param>
    /// <param name="input">Sent values (field id → value; null clears).</param>
    /// <param name="stored">Current stored JSON.</param>
    /// <param name="people">Project members (user fields).</param>
    /// <param name="creating">True on create (required fields must be present).</param>
    public static Outcome Apply(IReadOnlyList<CustomFieldInfo> defs, TicketType ticketType, JsonObject? input, string? stored,
        IReadOnlyCollection<Guid> people, bool creating)
    {
        var type = ticketType.ToString();
        var values = stored is null ? new JsonObject() : JsonNode.Parse(stored)!.AsObject();
        var changes = new List<FieldChange>();
        foreach (var (key, v) in input ?? [])
        {
            var def = Guid.TryParse(key, out var id) ? defs.FirstOrDefault(d => d.Id == id) : null;
            if (def is null || !CustomFieldRules.Applies(def.AppliesTo, type))
            {
                return Fail("A field was sent that this ticket doesn't have. Reload and try again.");
            }

            if (CustomFieldRules.Check(def.Type, def.Options, people, v) is { } error)
            {
                return Fail($"{def.Name}: {error}");
            }

            if (def.Required && CustomFieldRules.IsEmpty(v))
            {
                return Fail($"{def.Name} is required.");
            }

            var name = def.Id.ToString();
            var before = Show(values[name]);
            if (CustomFieldRules.IsEmpty(v))
            {
                values.Remove(name);
            }
            else
            {
                values[name] = v!.DeepClone();
            }

            if (before != Show(values[name]))
            {
                changes.Add(new FieldChange(def.Name, before, Show(values[name])));
            }
        }

        if (creating && defs.FirstOrDefault(d => d.Required && CustomFieldRules.Applies(d.AppliesTo, type) && CustomFieldRules.IsEmpty(values[d.Id.ToString()])) is { } missing)
        {
            return Fail($"{missing.Name} is required.");
        }

        return new Outcome(values.Count == 0 ? null : values.ToJsonString(), null, changes);

        static Outcome Fail(string message) => new(null, message, []);
    }

    /// <summary>The stored values as JSON for the API (null when none).</summary>
    /// <param name="stored">Stored JSON.</param>
    public static JsonNode? Read(string? stored) => stored is null ? null : JsonNode.Parse(stored);

    /// <summary>A value as activity text: strings bare, lists joined.</summary>
    private static string? Show(JsonNode? v) => v switch
    {
        null => null,
        JsonArray a => string.Join(", ", a.Select(x => x?.ToString())),
        JsonValue s when s.GetValueKind() == JsonValueKind.String => s.GetValue<string>(),
        _ => v.ToJsonString(),
    };
}
