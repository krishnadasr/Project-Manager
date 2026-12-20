using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Platform;
using Projects.Domain;

namespace Projects.Infrastructure;

/// <summary>
/// FR-14.4 (week 9): adds Reopened, In QA and Verified to existing workflows that have "Ready for QA".
/// Only missing names are added, so custom workflows keep every status they have; projects without Ready for QA are left alone and logged.
/// Idempotent: runs at every start, does nothing once each workflow has the three states.
/// </summary>
public static partial class QaStatesUpgrade
{
    /// <summary>Upgrades every org's projects. Returns how many projects got new statuses.</summary>
    /// <param name="services">Root service provider.</param>
    /// <param name="ct">Cancels the upgrade.</param>
    public static async Task<int> RunAsync(IServiceProvider services, CancellationToken ct = default)
    {
        List<Guid> orgs;
        await using (var scope = services.CreateAsyncScope())
        {
            orgs = await scope.ServiceProvider.GetRequiredService<ProjectsDbContext>().Projects.IgnoreQueryFilters()
                .Select(p => p.OrgId).Distinct().ToListAsync(ct);
        }

        var upgraded = 0;
        var skipped = new List<string>();
        foreach (var orgId in orgs)
        {
            await using var scope = services.CreateAsyncScope();
            using var asOrg = scope.ServiceProvider.GetRequiredService<TenantContext>().Use(orgId);
            var db = scope.ServiceProvider.GetRequiredService<ProjectsDbContext>();
            var statuses = (await db.Statuses.Where(s => s.DeletedAt == null).ToListAsync(ct)).ToLookup(s => s.ProjectId);
            foreach (var project in await db.Projects.Select(p => new { p.Id, p.Key }).ToListAsync(ct))
            {
                var list = statuses[project.Id].OrderBy(s => s.Position).ToList();
                if (Plan(list, project.Id) is not { } added)
                {
                    if (!list.Any(s => Is(s, "Ready for QA")))
                    {
                        skipped.Add(project.Key);
                    }

                    continue;
                }

                db.Statuses.AddRange(added);
                upgraded++;
            }

            await db.SaveChangesAsync(ct);
        }

        if (upgraded > 0)
        {
            var log = services.GetRequiredService<ILoggerFactory>().CreateLogger(typeof(QaStatesUpgrade));
            LogDone(log, upgraded, skipped.Count, string.Join(", ", skipped));
        }

        return upgraded;
    }

    /// <summary>
    /// Inserts the missing QA states into <paramref name="ordered"/> (renumbering positions) and returns the new rows;
    /// null when the workflow has no Ready for QA or already has all three.
    /// Reopened goes after the first To do status, In QA after Ready for QA, Verified after In QA.
    /// </summary>
    /// <param name="ordered">The project's live statuses in board order (positions are rewritten).</param>
    /// <param name="projectId">The project.</param>
    public static List<WorkflowStatus>? Plan(List<WorkflowStatus> ordered, Guid projectId)
    {
        var ready = ordered.FindIndex(s => Is(s, "Ready for QA"));
        if (ready < 0 || (ordered.Any(s => Is(s, "Reopened")) && ordered.Any(s => Is(s, "In QA")) && ordered.Any(s => Is(s, "Verified"))))
        {
            return null;
        }

        var added = new List<WorkflowStatus>();
        void Insert(string name, StatusCategory category, int at)
        {
            if (!ordered.Any(s => Is(s, name)))
            {
                var row = new WorkflowStatus { ProjectId = projectId, Name = name, Category = category };
                ordered.Insert(at, row);
                added.Add(row);
            }
        }

        Insert("In QA", StatusCategory.InProgress, ordered.FindIndex(s => Is(s, "Ready for QA")) + 1);
        Insert("Verified", StatusCategory.Done, ordered.FindIndex(s => Is(s, "In QA")) + 1);
        Insert("Reopened", StatusCategory.ToDo, ordered.FindIndex(s => s.Category == StatusCategory.ToDo) + 1);
        for (var i = 0; i < ordered.Count; i++)
        {
            ordered[i].Position = i;
        }

        return added;
    }

    /// <summary>Case-insensitive status name match.</summary>
    /// <param name="s">The status.</param>
    /// <param name="name">The name.</param>
    private static bool Is(WorkflowStatus s, string name) => s.Name.Equals(name, StringComparison.OrdinalIgnoreCase);

    [LoggerMessage(LogLevel.Warning, "QA states added to {Count} projects; {SkippedCount} skipped (no Ready for QA): {Skipped}")]
    private static partial void LogDone(ILogger log, int count, int skippedCount, string skipped);
}
