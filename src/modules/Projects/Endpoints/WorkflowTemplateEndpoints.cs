using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.EntityFrameworkCore;
using Platform;
using Projects.Domain;
using Projects.Infrastructure;

namespace Projects.Endpoints;

/// <summary>A status of a workflow template.</summary>
/// <param name="Name">Status name.</param>
/// <param name="Category">To do, in progress or done.</param>
public sealed record TemplateStatus(string? Name, StatusCategory Category);

/// <summary>Save one template.</summary>
/// <param name="Template">Which project template.</param>
/// <param name="Statuses">Its statuses in order; empty = back to the built-in ones.</param>
public sealed record WorkflowTemplateRequest(ProjectTemplate Template, TemplateStatus[]? Statuses);

/// <summary>FR-3.5: the org's own starting statuses per project template. New projects use them; existing projects don't change.</summary>
public static class WorkflowTemplateEndpoints
{
    /// <summary>Maps /api/org/workflow-templates (Owner and Org Admin).</summary>
    /// <param name="app">The route builder.</param>
    public static void MapWorkflowTemplateEndpoints(this IEndpointRouteBuilder app)
    {
        app.MapGet("/api/org/workflow-templates", List).RequireOrgPermission(Permissions.OrgAdmin);
        app.MapPut("/api/org/workflow-templates", Save).RequireOrgPermission(Permissions.OrgAdmin);
        app.MapGet("/api/projects/templates", List).RequireOrgPermission(Permissions.ProjectCreate); // the Create project preview
    }

    /// <summary>GET: every template with the statuses a new project gets.</summary>
    private static async Task<IResult> List(ProjectsDbContext db, CancellationToken ct)
    {
        var own = (await db.TemplateStatuses.OrderBy(s => s.Position).ToListAsync(ct)).ToLookup(s => s.Template);
        return Results.Ok(Enum.GetValues<ProjectTemplate>().Select(t => new
        {
            Template = t, Custom = own[t].Any(),
            Statuses = own[t].Any() ? own[t].Select(s => new TemplateStatus(s.Name, s.Category)) : WorkflowStatus.For(t).Select(s => new TemplateStatus(s.Name, s.Category)),
        }));
    }

    /// <summary>PUT: replaces a template's statuses.</summary>
    private static async Task<IResult> Save(WorkflowTemplateRequest req, ProjectsDbContext db, IAuditLog audit, CancellationToken ct)
    {
        var list = (req.Statuses ?? []).Select(s => (Name: s.Name?.Trim() ?? "", s.Category)).ToList();
        string? error =
            !Enum.IsDefined(req.Template) ? "Pick a template." :
            list.Count > 20 ? "Up to 20 statuses." :
            list.Any(s => s.Name.Length is 0 or > 40 || !Enum.IsDefined(s.Category)) ? "Each status needs a name (up to 40 characters)." :
            list.Select(s => s.Name).Distinct(StringComparer.OrdinalIgnoreCase).Count() != list.Count ? "Status names must be different." :
            list.Count > 0 && (list[0].Category != StatusCategory.ToDo || list.All(s => s.Category != StatusCategory.Done)) ? "Start with a To do status and keep at least one Done status." : null;
        if (error is not null)
        {
            return Results.ValidationProblem(new Dictionary<string, string[]> { ["statuses"] = [error] });
        }

        db.TemplateStatuses.RemoveRange(await db.TemplateStatuses.Where(s => s.Template == req.Template).ToListAsync(ct));
        db.TemplateStatuses.AddRange(list.Select((s, i) => new OrgTemplateStatus { Template = req.Template, Name = s.Name, Category = s.Category, Position = i }));
        await db.SaveChangesAsync(ct);
        await audit.WriteAsync(AuditActions.SettingsChanged, $"Workflow template: {req.Template}", list.Count == 0 ? "Reset" : string.Join(", ", list.Select(s => s.Name)), ct: ct);
        return Results.NoContent();
    }
}
