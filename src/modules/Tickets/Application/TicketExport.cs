using System.Globalization;
using System.Text;
using System.Text.Json.Nodes;
using Microsoft.EntityFrameworkCore;
using Platform;
using Projects.Application;
using Projects.Domain;
using Tickets.Domain;
using Tickets.Infrastructure;

namespace Tickets.Application;

/// <summary>A whole project's tickets as CSV (FR-12.3). The headers are the ones the import knows, so the file can come back in.</summary>
internal static class TicketExport
{
    /// <summary>Writes the CSV row by row; every cell goes through <see cref="Csv.Cell"/> (formula-safe).</summary>
    /// <param name="db">The module database.</param>
    /// <param name="projects">Projects module API.</param>
    /// <param name="projectId">The project.</param>
    /// <param name="to">Where the UTF-8 text goes; stays open.</param>
    /// <param name="ct">Cancels the export.</param>
    public static async Task CsvAsync(TicketsDbContext db, IProjectsApi projects, Guid projectId, Stream to, CancellationToken ct)
    {
        var key = await projects.GetKeyAsync(projectId, ct);
        var statuses = (await projects.GetStatusesAsync(projectId, ct)).ToDictionary(s => s.Id, s => s.Name);
        var people = (await projects.GetPeopleAsync(projectId, ct)).ToDictionary(p => p.UserId, p => p.Name);
        var fields = await projects.GetCustomFieldsAsync(projectId, ct);
        var sprints = await db.Sprints.Where(s => s.ProjectId == projectId).ToDictionaryAsync(s => s.Id, s => s.Name, ct);
        var milestones = await db.Milestones.Where(m => m.ProjectId == projectId).ToDictionaryAsync(m => m.Id, m => m.Name, ct);
        var numbers = await db.Tickets.Where(t => t.ProjectId == projectId).ToDictionaryAsync(t => t.Id, t => t.Number, ct);
        // Name(id): a person's name; someone who left the project stays "Former member".
        string Name(Guid? id) => id is { } u ? people.GetValueOrDefault(u, "Former member") : "";

        await using var csv = new StreamWriter(to, new UTF8Encoding(encoderShouldEmitUTF8Identifier: true), leaveOpen: true);
        await csv.WriteAsync(Csv.Line([
            "Key", "Title", "Type", "Status", "Assignee", "Reporter", "Priority", "Severity", "Points", "Hours", "Sprint", "Milestone", "Parent", "Start", "Due", "Labels", "Blocked",
            "Created", "Updated", "Description", "Steps", "Expected", "Actual", "Environment", .. fields.Select(f => f.Name)]));
        await foreach (var t in db.Tickets.AsNoTracking().Where(t => t.ProjectId == projectId).OrderBy(t => t.Number).AsAsyncEnumerable().WithCancellation(ct))
        {
            var custom = CustomValues.Read(t.Fields);
            await csv.WriteAsync(Csv.Line([
                $"{key}-{t.Number}", t.Title, t.Type.ToString(), statuses.GetValueOrDefault(t.StatusId, ""), Name(t.AssigneeUserId), Name(t.ReporterUserId), t.Priority.ToString(), t.Severity?.ToString() ?? "",
                t.Points?.ToString(CultureInfo.InvariantCulture) ?? "", t.Hours?.ToString(CultureInfo.InvariantCulture) ?? "",
                t.SprintId is { } s ? sprints.GetValueOrDefault(s, "") : "", t.MilestoneId is { } m ? milestones.GetValueOrDefault(m, "") : "",
                t.ParentId is { } p && numbers.TryGetValue(p, out var n) ? $"{key}-{n}" : "", Day(t.StartDate), Day(t.DueDate), string.Join("; ", t.Labels), t.BlockedReason ?? "",
                t.CreatedAt.ToString("yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture), t.UpdatedAt.ToString("yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture),
                t.Description ?? "", t.Steps ?? "", t.Expected ?? "", t.Actual ?? "", t.Environment ?? "",
                .. fields.Select(f => Value(f, custom?[f.Id.ToString()], Name))]));
        }
    }

    private static string Day(DateOnly? d) => d?.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture) ?? "";

    /// <summary>A custom value as text.</summary>
    private static string Value(CustomFieldInfo f, JsonNode? v, Func<Guid?, string> name) => v switch
    {
        null => "",
        JsonArray a => string.Join("; ", a.Select(x => x?.ToString())),
        _ when f.Type == CustomFieldType.User && Guid.TryParse(v.ToString(), out var id) => name(id),
        _ => v.ToString(),
    };
}

/// <summary>Tickets' part of the JSON export: sprints, milestones, tickets with everything on them, time and QA.</summary>
internal sealed class TicketsExport(TicketsDbContext db) : IProjectExportPart
{
    /// <inheritdoc />
    public string Section => "work";

    /// <inheritdoc />
    public Task<object> ExportAsync(Guid projectId, CancellationToken ct)
    {
        var ids = db.Tickets.Where(t => t.ProjectId == projectId).Select(t => t.Id);
        var runs = db.TestRuns.Where(r => r.ProjectId == projectId).Select(r => r.Id);
        return Task.FromResult<object>(new
        {
            Sprints = db.Sprints.AsNoTracking().Where(s => s.ProjectId == projectId).OrderBy(s => s.Number).Rows(),
            Milestones = db.Milestones.AsNoTracking().Where(m => m.ProjectId == projectId).Rows(),
            Tickets = db.Tickets.AsNoTracking().Where(t => t.ProjectId == projectId).OrderBy(t => t.Number).Rows(),
            Links = db.Links.AsNoTracking().Where(l => ids.Contains(l.TicketId)).Rows(),
            Checklists = db.Checklist.AsNoTracking().Where(c => ids.Contains(c.TicketId)).Rows(),
            Activity = db.Activity.AsNoTracking().Where(a => ids.Contains(a.TicketId)).OrderBy(a => a.At).Rows(),
            Time = db.TimeEntries.AsNoTracking().Where(e => e.ProjectId == projectId).Rows(),
            TestSuites = db.TestSuites.AsNoTracking().Where(x => x.ProjectId == projectId).Rows(),
            TestCases = db.TestCases.AsNoTracking().Where(x => x.ProjectId == projectId).Rows(),
            TestRuns = db.TestRuns.AsNoTracking().Where(x => x.ProjectId == projectId).Rows(),
            TestResults = db.TestResults.AsNoTracking().Where(x => runs.Contains(x.RunId)).Rows(),
        });
    }
}
