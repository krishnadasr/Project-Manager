using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.EntityFrameworkCore;
using Orgs.Application;
using Platform;
using Projects.Domain;
using Projects.Infrastructure;

namespace Projects.Endpoints;

/// <summary>New or edited custom field (Fields tab). Type can't change after create.</summary>
/// <param name="Name">Label.</param>
/// <param name="Type">Kind of value (create only).</param>
/// <param name="Required">Must be filled on create.</param>
/// <param name="AppliesTo">Ticket types; empty = all.</param>
/// <param name="Options">Choices for selects.</param>
public sealed record CustomFieldRequest(string? Name, CustomFieldType? Type, bool Required, string[]? AppliesTo, string[]? Options);

/// <summary>Fields tab (FR-3.6, FR-3.7): custom ticket fields per project, Free plan max 3.</summary>
public static class CustomFieldEndpoints
{
    /// <summary>Ticket types a field can apply to.</summary>
    private static readonly string[] TicketTypes = ["Story", "Task", "Bug", "SubTask"];

    /// <summary>Maps /api/projects/{projectId}/fields.</summary>
    /// <param name="app">The route builder.</param>
    public static void MapCustomFieldEndpoints(this IEndpointRouteBuilder app)
    {
        var fields = app.MapGroup("/api/projects/{projectId:guid}/fields");
        fields.MapGet("/", List).RequireProjectPermission(Permissions.ProjectView);
        fields.MapPost("/", Create).RequireProjectPermission(Permissions.ProjectSettingsEdit);
        fields.MapPut("/{fieldId:guid}", Edit).RequireProjectPermission(Permissions.ProjectSettingsEdit);
        fields.MapDelete("/{fieldId:guid}", Delete).RequireProjectPermission(Permissions.ProjectSettingsEdit);
        fields.MapPost("/{fieldId:guid}/restore", Restore).RequireProjectPermission(Permissions.ProjectSettingsEdit);
    }

    /// <summary>GET: live fields, plus fields deleted in the last 30 days (restorable), and the plan limit.</summary>
    /// <param name="projectId">The project.</param>
    /// <param name="db">The module database.</param>
    /// <param name="orgs">Reads the org's plan.</param>
    /// <param name="ct">Cancels the request.</param>
    private static async Task<IResult> List(Guid projectId, ProjectsDbContext db, IOrgsApi orgs, CancellationToken ct)
    {
        var since = DateTimeOffset.UtcNow - CustomField.RestoreFor;
        var rows = await db.CustomFields.AsNoTracking().Where(f => f.ProjectId == projectId && (f.DeletedAt == null || f.DeletedAt > since))
            .OrderBy(f => f.Position).ToListAsync(ct);
        return Results.Ok(new
        {
            Limit = Plans.MaxCustomFields(await orgs.GetPlanAsync(ct)),
            Fields = rows.Select(f => new { f.Id, f.Name, f.Type, f.Required, f.AppliesTo, f.Options, f.DeletedAt }),
        });
    }

    /// <summary>POST: adds a field; the Free plan's 4th live field gets 402 with an upgrade message.</summary>
    /// <param name="projectId">The project.</param>
    /// <param name="req">The field.</param>
    /// <param name="db">The module database.</param>
    /// <param name="orgs">Reads the org's plan.</param>
    /// <param name="ct">Cancels the request.</param>
    private static async Task<IResult> Create(Guid projectId, CustomFieldRequest req, ProjectsDbContext db, IOrgsApi orgs, CancellationToken ct)
    {
        if (req.Type is not { } type)
        {
            return Invalid("type", "Pick a field type.");
        }

        if (Check(req, type) is { } error)
        {
            return error;
        }

        if (await OverLimitAsync(projectId, db, orgs, ct) is { } limit)
        {
            return limit;
        }

        var position = await db.CustomFields.Where(f => f.ProjectId == projectId).MaxAsync(f => (int?)f.Position, ct) ?? 0;
        var field = new CustomField
        {
            ProjectId = projectId, Name = req.Name!.Trim(), Type = type, Required = req.Required,
            AppliesTo = Types(req.AppliesTo), Options = Options(req.Options, type), Position = position + 1,
        };
        db.CustomFields.Add(field);
        await db.SaveChangesAsync(ct);
        return Results.Created($"/api/projects/{projectId}/fields/{field.Id}", new { field.Id });
    }

    /// <summary>PUT: name, required, types and options (type is fixed).</summary>
    /// <param name="projectId">The project.</param>
    /// <param name="fieldId">The field.</param>
    /// <param name="req">The new values.</param>
    /// <param name="db">The module database.</param>
    /// <param name="ct">Cancels the request.</param>
    private static async Task<IResult> Edit(Guid projectId, Guid fieldId, CustomFieldRequest req, ProjectsDbContext db, CancellationToken ct)
    {
        var field = await db.CustomFields.FirstOrDefaultAsync(f => f.Id == fieldId && f.ProjectId == projectId && f.DeletedAt == null, ct);
        if (field is null)
        {
            return PermissionFilters.NotFound();
        }

        if (Check(req, field.Type) is { } error)
        {
            return error;
        }

        field.Name = req.Name!.Trim();
        field.Required = req.Required;
        field.AppliesTo = Types(req.AppliesTo);
        field.Options = Options(req.Options, field.Type);
        await db.SaveChangesAsync(ct);
        return Results.NoContent();
    }

    /// <summary>DELETE: hides the field; ticket values stay for a restore (the UI asks first).</summary>
    /// <param name="projectId">The project.</param>
    /// <param name="fieldId">The field.</param>
    /// <param name="db">The module database.</param>
    /// <param name="ct">Cancels the request.</param>
    private static async Task<IResult> Delete(Guid projectId, Guid fieldId, ProjectsDbContext db, IAuditLog audit, CancellationToken ct)
    {
        var name = await db.CustomFields.Where(f => f.Id == fieldId && f.ProjectId == projectId).Select(f => f.Name).FirstOrDefaultAsync(ct);
        var n = await db.CustomFields.Where(f => f.Id == fieldId && f.ProjectId == projectId && f.DeletedAt == null)
            .ExecuteUpdateAsync(s => s.SetProperty(f => f.DeletedAt, DateTimeOffset.UtcNow), ct);
        if (n == 0)
        {
            return PermissionFilters.NotFound();
        }

        await audit.WriteAsync(AuditActions.FieldDeleted, name, ct: ct);
        return Results.NoContent();
    }

    /// <summary>POST …/restore: brings a field deleted in the last 30 days back, if the plan has room.</summary>
    /// <param name="projectId">The project.</param>
    /// <param name="fieldId">The field.</param>
    /// <param name="db">The module database.</param>
    /// <param name="orgs">Reads the org's plan.</param>
    /// <param name="ct">Cancels the request.</param>
    private static async Task<IResult> Restore(Guid projectId, Guid fieldId, ProjectsDbContext db, IOrgsApi orgs, CancellationToken ct)
    {
        var since = DateTimeOffset.UtcNow - CustomField.RestoreFor;
        var field = await db.CustomFields.FirstOrDefaultAsync(f => f.Id == fieldId && f.ProjectId == projectId && f.DeletedAt > since, ct);
        if (field is null)
        {
            return PermissionFilters.NotFound();
        }

        if (await OverLimitAsync(projectId, db, orgs, ct) is { } limit)
        {
            return limit;
        }

        field.DeletedAt = null;
        await db.SaveChangesAsync(ct);
        return Results.NoContent();
    }

    /// <summary>402 with an upgrade message when the plan's field limit is reached; null when there is room.</summary>
    private static async Task<IResult?> OverLimitAsync(Guid projectId, ProjectsDbContext db, IOrgsApi orgs, CancellationToken ct)
    {
        var max = Plans.MaxCustomFields(await orgs.GetPlanAsync(ct));
        return max is { } m && await db.CustomFields.CountAsync(f => f.ProjectId == projectId && f.DeletedAt == null, ct) >= m
            ? Results.Problem(statusCode: 402, title: $"The Free plan has up to {m} custom fields per project. Upgrade to Pro for unlimited fields.")
            : null;
    }

    /// <summary>Name 1–60 characters; known ticket types; selects need 1–50 options of up to 60 characters.</summary>
    private static IResult? Check(CustomFieldRequest req, CustomFieldType type)
    {
        if (string.IsNullOrWhiteSpace(req.Name) || req.Name.Trim().Length > 60)
        {
            return Invalid("name", "Name the field (up to 60 characters).");
        }

        if (req.AppliesTo?.Any(t => !TicketTypes.Contains(t)) == true)
        {
            return Invalid("appliesTo", "Pick ticket types: Story, Task, Bug or Sub-task.");
        }

        var options = Options(req.Options, type);
        return type is CustomFieldType.SingleSelect or CustomFieldType.MultiSelect && (options.Count is 0 or > 50 || options.Any(o => o.Length > 60))
            ? Invalid("options", "Add 1 to 50 options, each up to 60 characters.")
            : null;
    }

    /// <summary>Distinct ticket types.</summary>
    private static List<string> Types(string[]? types) => types?.Distinct().ToList() ?? [];

    /// <summary>Trimmed, distinct, non-empty options; none for other types.</summary>
    private static List<string> Options(string[]? options, CustomFieldType type) =>
        type is CustomFieldType.SingleSelect or CustomFieldType.MultiSelect
            ? options?.Select(o => o.Trim()).Where(o => o.Length > 0).Distinct().ToList() ?? []
            : [];

    /// <summary>400 with one field message.</summary>
    private static IResult Invalid(string field, string message) =>
        Results.ValidationProblem(new Dictionary<string, string[]> { [field] = [message] });
}
