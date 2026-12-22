using System.Text.Json;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using Platform;
using Projects.Application;
using Projects.Domain;
using Tickets.Application;
using Tickets.Domain;
using Tickets.Infrastructure;

namespace Tickets.Endpoints;

/// <summary>Suite (folder) form.</summary>
/// <param name="Name">Folder name.</param>
public sealed record SuiteRequest(string? Name);

/// <summary>Test case form (create and edit send every field).</summary>
/// <param name="Title">What it checks.</param>
/// <param name="SuiteId">Folder; null = none.</param>
/// <param name="Preconditions">What must be true first.</param>
/// <param name="Steps">Ordered steps.</param>
/// <param name="Expected">Expected result.</param>
/// <param name="Priority">Priority; null = Medium.</param>
/// <param name="Tags">Tags.</param>
/// <param name="StoryIds">Linked stories (tickets of this project).</param>
public sealed record CaseRequest(string? Title, Guid? SuiteId, string? Preconditions, string[]? Steps, string? Expected, Priority? Priority, string[]? Tags, Guid[]? StoryIds);

/// <summary>New run. Cases are picked by suite, tag, linked story or id (any match); none of these = every case.</summary>
/// <param name="Name">Run name.</param>
/// <param name="SprintId">Sprint it tests.</param>
/// <param name="MilestoneId">Release it tests.</param>
/// <param name="Environment">Where it runs.</param>
/// <param name="AssigneeUserId">Who runs it.</param>
/// <param name="SuiteIds">Pick cases in these suites.</param>
/// <param name="Tags">Pick cases with these tags.</param>
/// <param name="StoryIds">Pick cases linked to these stories.</param>
/// <param name="CaseIds">Pick these cases.</param>
public sealed record RunRequest(
    string? Name, Guid? SprintId, Guid? MilestoneId, string? Environment, Guid? AssigneeUserId, Guid[]? SuiteIds, string[]? Tags, Guid[]? StoryIds, Guid[]? CaseIds);

/// <summary>A case result.</summary>
/// <param name="Status">Outcome.</param>
/// <param name="Comment">Note (actual result on failure).</param>
/// <param name="FileIds">Drive files attached (screenshots, logs).</param>
public sealed record ResultRequest(TestResultStatus? Status, string? Comment, Guid[]? FileIds);

/// <summary>FR-14: test cases, runs, failed → bug and release readiness. Read = project view; write = qa.manage (Tester, Team Lead, PM).</summary>
public static class QaEndpoints
{
    /// <summary>Maps /api/projects/{projectId}/qa/* and …/milestones/{milestoneId}/readiness.</summary>
    /// <param name="app">The route builder.</param>
    public static void MapQaEndpoints(this IEndpointRouteBuilder app)
    {
        var g = app.MapGroup("/api/projects/{projectId:guid}/qa");
        g.MapGet("/suites", (Guid projectId, TicketsDbContext db, CancellationToken ct) =>
            db.TestSuites.Where(s => s.ProjectId == projectId).OrderBy(s => s.Name).Select(s => new { s.Id, s.Name }).ToListAsync(ct))
            .RequireProjectPermission(Permissions.ProjectView);
        g.MapPost("/suites", AddSuite).RequireProjectPermission(Permissions.QaManage);
        g.MapPut("/suites/{suiteId:guid}", RenameSuite).RequireProjectPermission(Permissions.QaManage);
        g.MapDelete("/suites/{suiteId:guid}", DeleteSuite).RequireProjectPermission(Permissions.QaManage);
        g.MapGet("/cases", ListCases).RequireProjectPermission(Permissions.ProjectView);
        g.MapGet("/cases/{caseId:guid}", GetCase).RequireProjectPermission(Permissions.ProjectView);
        g.MapPost("/cases", AddCase).RequireProjectPermission(Permissions.QaManage);
        g.MapPut("/cases/{caseId:guid}", EditCase).RequireProjectPermission(Permissions.QaManage);
        g.MapDelete("/cases/{caseId:guid}", ArchiveCase).RequireProjectPermission(Permissions.QaManage);
        g.MapGet("/runs", ListRuns).RequireProjectPermission(Permissions.ProjectView);
        g.MapGet("/runs/{runId:guid}", GetRun).RequireProjectPermission(Permissions.ProjectView);
        g.MapPost("/runs", AddRun).RequireProjectPermission(Permissions.QaManage);
        g.MapDelete("/runs/{runId:guid}", DeleteRun).RequireProjectPermission(Permissions.QaManage);
        g.MapPut("/runs/{runId:guid}/results/{resultId:guid}", SetResult).RequireProjectPermission(Permissions.QaManage);
        g.MapPost("/runs/{runId:guid}/finish", FinishRun).RequireProjectPermission(Permissions.QaManage);
        g.MapPost("/runs/{runId:guid}/results/{resultId:guid}/bug", FileBug).RequireProjectPermission(Permissions.QaManage);
        app.MapGet("/api/projects/{projectId:guid}/milestones/{milestoneId:guid}/readiness", Readiness).RequireProjectPermission(Permissions.ProjectView);
    }

    /// <summary>POST …/qa/suites.</summary>
    private static async Task<IResult> AddSuite(Guid projectId, SuiteRequest req, TicketsDbContext db, CancellationToken ct)
    {
        if (TicketEndpoints.Blank(req.Name) is not { Length: <= 100 } name)
        {
            return TicketEndpoints.Invalid("name", "Name the folder (up to 100 characters).");
        }

        var suite = new TestSuite { ProjectId = projectId, Name = name };
        db.TestSuites.Add(suite);
        await db.SaveChangesAsync(ct);
        return Results.Created($"/api/projects/{projectId}/qa/suites/{suite.Id}", new { suite.Id, suite.Name });
    }

    /// <summary>PUT …/qa/suites/{suiteId}: rename.</summary>
    private static async Task<IResult> RenameSuite(Guid projectId, Guid suiteId, SuiteRequest req, TicketsDbContext db, CancellationToken ct)
    {
        if (!await db.TestSuites.AnyAsync(s => s.Id == suiteId && s.ProjectId == projectId, ct))
        {
            return PermissionFilters.NotFound();
        }

        if (TicketEndpoints.Blank(req.Name) is not { Length: <= 100 } name)
        {
            return TicketEndpoints.Invalid("name", "Name the folder (up to 100 characters).");
        }

        return await db.TestSuites.Where(s => s.Id == suiteId && s.ProjectId == projectId).ExecuteUpdateAsync(u => u.SetProperty(s => s.Name, name), ct) == 0
            ? PermissionFilters.NotFound() : Results.NoContent();
    }

    /// <summary>DELETE …/qa/suites/{suiteId}: its cases stay, without a folder.</summary>
    private static async Task<IResult> DeleteSuite(Guid projectId, Guid suiteId, TicketsDbContext db, CancellationToken ct)
    {
        if (!await db.TestSuites.AnyAsync(s => s.Id == suiteId && s.ProjectId == projectId, ct))
        {
            return PermissionFilters.NotFound();
        }

        await db.TestCases.Where(c => c.SuiteId == suiteId).ExecuteUpdateAsync(u => u.SetProperty(c => c.SuiteId, (Guid?)null), ct);
        await db.TestSuites.Where(s => s.Id == suiteId).ExecuteDeleteAsync(ct);
        return Results.NoContent();
    }

    /// <summary>GET …/qa/cases: live cases, optionally in one suite or with one tag.</summary>
    private static async Task<IResult> ListCases(Guid projectId, Guid? suiteId, string? tag, HttpContext http, TicketsDbContext db, CancellationToken ct)
    {
        var q = db.TestCases.Where(c => c.ProjectId == projectId && c.ArchivedAt == null);
        q = suiteId is { } s ? q.Where(c => c.SuiteId == s) : q;
        q = tag is { Length: > 0 } t ? q.Where(c => c.Tags.Contains(t.ToLowerInvariant())) : q;
        var cases = await q.OrderBy(c => c.Number).Take(1000).ToListAsync(ct);
        var ids = cases.Select(c => c.Id).ToList();
        // Last result = the newest result that was actually run (pass, fail, blocked, skipped), across runs.
        var last = (await db.TestResults.Where(r => ids.Contains(r.CaseId) && r.At != null).GroupBy(r => r.CaseId)
            .Select(g => g.OrderByDescending(r => r.At).Select(r => new { r.CaseId, r.Status, r.At }).First()).ToListAsync(ct)).ToDictionary(r => r.CaseId);
        var stories = await StoriesAsync([.. cases.SelectMany(c => c.StoryIds).Distinct()], http.ProjectAccess().Key, db, ct);
        return Results.Ok(cases.Select(c => new
        {
            c.Id, c.Number, c.Title, c.SuiteId, c.Priority, c.Tags, c.StoryIds, c.Version, Steps = c.Steps.Count, c.UpdatedAt,
            LastResult = last.TryGetValue(c.Id, out var l) ? l.Status : (TestResultStatus?)null, LastRunAt = l?.At, Stories = stories.Where(s => c.StoryIds.Contains(s.Id)),
        }));
    }

    /// <summary>GET …/qa/cases/{caseId}: the case with its linked stories' keys.</summary>
    private static async Task<IResult> GetCase(Guid projectId, Guid caseId, HttpContext http, TicketsDbContext db, CancellationToken ct)
    {
        var c = await db.TestCases.FirstOrDefaultAsync(x => x.Id == caseId && x.ProjectId == projectId, ct);
        return c is null ? PermissionFilters.NotFound() : Results.Ok(new
        {
            c.Id, c.Number, c.Title, c.SuiteId, c.Preconditions, c.Steps, c.Expected, c.Priority, c.Tags, c.Version, c.UpdatedAt, c.ArchivedAt,
            Stories = await StoriesAsync(c.StoryIds, http.ProjectAccess().Key, db, ct),
        });
    }

    /// <summary>POST …/qa/cases.</summary>
    private static async Task<IResult> AddCase(Guid projectId, CaseRequest req, TicketsDbContext db, CancellationToken ct)
    {
        var c = new TestCase { ProjectId = projectId, Title = "" };
        if (await ApplyAsync(c, req, projectId, db, ct) is { } error)
        {
            return error;
        }

        c.Number = await db.TestCases.Where(x => x.ProjectId == projectId).MaxAsync(x => (int?)x.Number, ct) ?? 0;
        c.Number++; // shortcut: two cases created at the same instant hit the unique index (one 500, retry works); fine for QA volumes
        db.TestCases.Add(c);
        await db.SaveChangesAsync(ct);
        return Results.Created($"/api/projects/{projectId}/qa/cases/{c.Id}", new { c.Id, c.Number, c.Version });
    }

    /// <summary>PUT …/qa/cases/{caseId}: a content change bumps the version (past runs keep their copy).</summary>
    private static async Task<IResult> EditCase(Guid projectId, Guid caseId, CaseRequest req, TicketsDbContext db, CancellationToken ct)
    {
        var c = await db.TestCases.FirstOrDefaultAsync(x => x.Id == caseId && x.ProjectId == projectId && x.ArchivedAt == null, ct);
        if (c is null)
        {
            return PermissionFilters.NotFound();
        }

        var before = Content(c);
        if (await ApplyAsync(c, req, projectId, db, ct) is { } error)
        {
            return error;
        }

        if (Content(c) != before)
        {
            c.Version++;
        }

        c.UpdatedAt = DateTimeOffset.UtcNow;
        await db.SaveChangesAsync(ct);
        return Results.Ok(new { c.Id, c.Version });
    }

    /// <summary>DELETE …/qa/cases/{caseId}: archives it; runs keep their copy.</summary>
    private static async Task<IResult> ArchiveCase(Guid projectId, Guid caseId, TicketsDbContext db, CancellationToken ct) =>
        await db.TestCases.Where(c => c.Id == caseId && c.ProjectId == projectId && c.ArchivedAt == null)
            .ExecuteUpdateAsync(u => u.SetProperty(c => c.ArchivedAt, DateTimeOffset.UtcNow), ct) == 0 ? PermissionFilters.NotFound() : Results.NoContent();

    /// <summary>GET …/qa/runs: runs, newest first, with progress.</summary>
    private static async Task<IResult> ListRuns(Guid projectId, Guid? milestoneId, TicketsDbContext db, CancellationToken ct)
    {
        var runs = await db.TestRuns.Where(r => r.ProjectId == projectId && (milestoneId == null || r.MilestoneId == milestoneId))
            .OrderByDescending(r => r.CreatedAt).Take(200).ToListAsync(ct);
        var ids = runs.Select(r => r.Id).ToList();
        var statuses = (await db.TestResults.Where(x => ids.Contains(x.RunId)).Select(x => new { x.RunId, x.Status }).ToListAsync(ct)).ToLookup(x => x.RunId, x => x.Status);
        return Results.Ok(runs.Select(r => new
        {
            r.Id, r.Name, r.SprintId, r.MilestoneId, r.Environment, r.AssigneeUserId, r.CreatedAt, r.FinishedAt, Progress = QaMath.Progress([.. statuses[r.Id]]),
        }));
    }

    /// <summary>GET …/qa/runs/{runId}: the run, every result (with its bug key) and progress.</summary>
    private static async Task<IResult> GetRun(Guid projectId, Guid runId, HttpContext http, TicketsDbContext db, IProjectsApi projects, CancellationToken ct)
    {
        var run = await db.TestRuns.FirstOrDefaultAsync(r => r.Id == runId && r.ProjectId == projectId, ct);
        if (run is null)
        {
            return PermissionFilters.NotFound();
        }

        var key = http.ProjectAccess().Key;
        var results = await db.TestResults.Where(x => x.RunId == runId).OrderBy(x => x.Position).ToListAsync(ct);
        var bugIds = results.Where(r => r.BugTicketId != null).Select(r => r.BugTicketId!.Value).ToList();
        var bugs = await db.Tickets.Where(t => bugIds.Contains(t.Id)).ToDictionaryAsync(t => t.Id, t => $"{key}-{t.Number}", ct);
        var stories = await StoriesAsync([.. results.SelectMany(r => r.StoryIds).Distinct()], key, db, ct);
        return Results.Ok(new
        {
            run.Id, run.Name, run.SprintId, run.MilestoneId, run.Environment, run.AssigneeUserId, run.CreatedAt, run.FinishedAt,
            Progress = QaMath.Progress([.. results.Select(r => r.Status)]),
            People = await projects.GetPeopleAsync(projectId, ct),
            Results = results.Select(r => new
            {
                r.Id, r.CaseId, r.CaseVersion, r.Title, r.Preconditions, r.Steps, r.Expected, r.Priority, r.Status, r.Comment, r.ByName, r.At, r.FileIds,
                Stories = stories.Where(s => r.StoryIds.Contains(s.Id)),
                Bug = r.BugTicketId is { } b && bugs.TryGetValue(b, out var bugKey) ? new { Id = b, Key = bugKey } : null,
            }),
        });
    }

    /// <summary>POST …/qa/runs: copies the picked cases (current versions) into a new run.</summary>
    private static async Task<IResult> AddRun(
        Guid projectId, RunRequest req, HttpContext http, TicketsDbContext db, IProjectsApi projects, ICurrentUser me, CancellationToken ct)
    {
        if (TicketEndpoints.Blank(req.Name) is not { Length: <= 200 } name)
        {
            return TicketEndpoints.Invalid("name", "Name the run (up to 200 characters).");
        }

        if (req.SprintId is { } sid && !await db.Sprints.AnyAsync(s => s.Id == sid && s.ProjectId == projectId, ct))
        {
            return TicketEndpoints.Invalid("sprintId", "Pick a sprint of this project.");
        }

        if (req.MilestoneId is { } mid && !await db.Milestones.AnyAsync(m => m.Id == mid && m.ProjectId == projectId, ct))
        {
            return TicketEndpoints.Invalid("milestoneId", "Pick a release of this project.");
        }

        if (req.AssigneeUserId is { } who && (await projects.GetPeopleAsync(projectId, ct)).All(p => p.UserId != who || !p.Active))
        {
            return TicketEndpoints.Invalid("assigneeUserId", "Pick a member of this project.");
        }

        if (TicketEndpoints.Blank(req.Environment) is { Length: > 500 })
        {
            return TicketEndpoints.Invalid("environment", "Keep the environment under 500 characters.");
        }

        var (suites, tags, stories, ids) = (req.SuiteIds ?? [], (req.Tags ?? []).Select(t => t.Trim().ToLowerInvariant()).ToArray(), req.StoryIds ?? [], req.CaseIds ?? []);
        var all = suites.Length + tags.Length + stories.Length + ids.Length == 0;
        var cases = (await db.TestCases.Where(c => c.ProjectId == projectId && c.ArchivedAt == null).OrderBy(c => c.Title).ToListAsync(ct))
            .Where(c => all || ids.Contains(c.Id) || (c.SuiteId is { } s && suites.Contains(s)) || c.Tags.Intersect(tags).Any() || c.StoryIds.Intersect(stories).Any())
            .Take(1000).ToList();
        if (cases.Count == 0)
        {
            return TicketEndpoints.Invalid("caseIds", "No test cases match. Pick a suite, tag, story or case.");
        }

        var run = new TestRun
        {
            ProjectId = projectId, Name = name, SprintId = req.SprintId, MilestoneId = req.MilestoneId,
            Environment = TicketEndpoints.Blank(req.Environment), AssigneeUserId = req.AssigneeUserId, CreatedBy = me.UserId,
        };
        db.TestRuns.Add(run);
        db.TestResults.AddRange(cases.Select((c, i) => new TestResult
        {
            RunId = run.Id, CaseId = c.Id, CaseVersion = c.Version, Position = i, Title = c.Title, Preconditions = c.Preconditions,
            Steps = [.. c.Steps], Expected = c.Expected, Priority = c.Priority, StoryIds = [.. c.StoryIds],
        }));
        if (run.AssigneeUserId is { } assignee && assignee != me.UserId)
        {
            db.Outbox.Add(new TestRunAssigned(run.Id, projectId, http.ProjectAccess().Key, name, assignee, me.Name, run.CreatedAt));
        }

        await db.SaveChangesAsync(ct);
        return Results.Created($"/api/projects/{projectId}/qa/runs/{run.Id}", new { run.Id, Cases = cases.Count });
    }

    /// <summary>DELETE …/qa/runs/{runId}.</summary>
    private static async Task<IResult> DeleteRun(Guid projectId, Guid runId, TicketsDbContext db, CancellationToken ct)
    {
        if (!await db.TestRuns.AnyAsync(r => r.Id == runId && r.ProjectId == projectId, ct))
        {
            return PermissionFilters.NotFound();
        }

        await db.TestResults.Where(x => x.RunId == runId).ExecuteDeleteAsync(ct);
        await db.TestRuns.Where(r => r.Id == runId).ExecuteDeleteAsync(ct);
        return Results.NoContent();
    }

    /// <summary>POST …/runs/{runId}/finish: closes the run; its results are locked (Not run stays Not run and counts in the pass rate).</summary>
    private static async Task<IResult> FinishRun(Guid projectId, Guid runId, TicketsDbContext db, TimeProvider time, CancellationToken ct)
    {
        var run = await db.TestRuns.FirstOrDefaultAsync(r => r.Id == runId && r.ProjectId == projectId, ct);
        if (run is null)
        {
            return PermissionFilters.NotFound();
        }

        run.FinishedAt ??= time.GetUtcNow();
        await db.SaveChangesAsync(ct);
        return Results.NoContent();
    }

    /// <summary>PUT …/runs/{runId}/results/{resultId}: pass, fail, blocked, skipped or back to not run, with who, when, note and files.</summary>
    private static async Task<IResult> SetResult(Guid projectId, Guid runId, Guid resultId, ResultRequest req, TicketsDbContext db, ICurrentUser me, CancellationToken ct)
    {
        var r = await ResultAsync(projectId, runId, resultId, db, ct);
        if (r is null)
        {
            return PermissionFilters.NotFound();
        }

        if (await db.TestRuns.AnyAsync(x => x.Id == runId && x.FinishedAt != null, ct))
        {
            return Results.Problem(statusCode: 409, title: "This run is finished. Start a new run to test again.");
        }

        if (req.Status is not { } status || !Enum.IsDefined(status))
        {
            return TicketEndpoints.Invalid("status", "Pick pass, fail, blocked or skipped.");
        }

        if (TicketEndpoints.Blank(req.Comment) is { Length: > 2000 })
        {
            return TicketEndpoints.Invalid("comment", "Keep the note under 2000 characters.");
        }

        if (req.FileIds is { Length: > 10 })
        {
            return TicketEndpoints.Invalid("fileIds", "Attach at most 10 files.");
        }

        r.Status = status;
        r.Comment = TicketEndpoints.Blank(req.Comment);
        r.FileIds = [.. (req.FileIds ?? []).Distinct()];
        var run = status != TestResultStatus.NotRun;
        (r.ByUserId, r.ByName, r.At) = (run ? me.UserId : null, run ? me.Name : null, run ? DateTimeOffset.UtcNow : null);
        await db.SaveChangesAsync(ct);
        return Results.NoContent();
    }

    /// <summary>
    /// POST …/results/{resultId}/bug: files a Bug from a failed result (FR-14.3): steps, expected, actual (the note), environment (the run),
    /// severity (from the case priority), the run's release, and a Relates link to each linked story. The result keeps the bug.
    /// </summary>
    private static async Task<IResult> FileBug(
        Guid projectId, Guid runId, Guid resultId, HttpContext http, TicketsDbContext db, IProjectsApi projects, ICurrentUser me, WorkloadQueries workload, CancellationToken ct)
    {
        var r = await ResultAsync(projectId, runId, resultId, db, ct);
        if (r is null)
        {
            return PermissionFilters.NotFound();
        }

        if (!http.ProjectAccess().Can(Permissions.TicketCreate))
        {
            return PermissionFilters.Forbidden();
        }

        if (r.Status != TestResultStatus.Failed)
        {
            return Results.Problem(statusCode: 409, title: "Only a failed result can become a bug.");
        }

        if (r.BugTicketId is not null)
        {
            return Results.Problem(statusCode: 409, title: "This result already has a bug.");
        }

        var run = await db.TestRuns.FirstAsync(x => x.Id == runId, ct);
        var title = $"Fails: {r.Title}";
        var created = await TicketEndpoints.Create(projectId, new CreateTicketRequest(
            TicketType.Bug, title.Length > 200 ? title[..200] : title, $"Found by test run “{run.Name}” (case v{r.CaseVersion}).", null, null, null, null, null, ["qa"], null, null,
            Cap(string.Join('\n', r.Steps.Select((s, i) => $"{i + 1}. {s}")), 4000), r.Expected, r.Comment, run.Environment, QaMath.SeverityFor(r.Priority),
            MilestoneId: run.MilestoneId), http, db, projects, me, workload, ct);
        if (created is not IValueHttpResult { Value: { } value })
        {
            return created;
        }

        var bugId = JsonSerializer.SerializeToElement(value).GetProperty("Id").GetGuid();
        var stories = await db.Tickets.Where(t => r.StoryIds.Contains(t.Id) && t.ProjectId == projectId).Select(t => t.Id).ToListAsync(ct);
        foreach (var story in stories)
        {
            db.Links.Add(new TicketLink { TicketId = bugId, OtherTicketId = story, Type = LinkType.Relates });
            db.Links.Add(new TicketLink { TicketId = story, OtherTicketId = bugId, Type = LinkType.Relates });
        }

        r.BugTicketId = bugId;
        await db.SaveChangesAsync(ct);
        return created;
    }

    /// <summary>
    /// GET …/milestones/{milestoneId}/readiness (FR-14.5): open bugs by severity, the latest run's pass rate, stories not Verified, and a verdict.
    /// Critical = Critical or Blocker severity; High = Major. Thresholds come from config (Qa:Readiness).
    /// </summary>
    private static async Task<IResult> Readiness(
        Guid projectId, Guid milestoneId, TicketsDbContext db, IProjectsApi projects, IOptions<ReadinessThresholds> limits, CancellationToken ct)
    {
        var m = await db.Milestones.FirstOrDefaultAsync(x => x.Id == milestoneId && x.ProjectId == projectId, ct);
        if (m is null)
        {
            return PermissionFilters.NotFound();
        }

        var statuses = await projects.GetStatusesAsync(projectId, ct);
        var done = statuses.Where(s => s.Category == StatusCategory.Done).Select(s => s.Id).ToHashSet();
        var verified = statuses.Any(s => QaStates.IsVerified(s.Name)) ? statuses.Where(s => QaStates.IsVerified(s.Name)).Select(s => s.Id).ToHashSet() : done;
        var tickets = await db.Tickets.Where(t => t.MilestoneId == milestoneId).Select(t => new { t.Type, t.StatusId, t.Severity }).ToListAsync(ct);
        var openBugs = tickets.Where(t => t.Type == TicketType.Bug && !done.Contains(t.StatusId)).ToList();
        var bySeverity = Enum.GetValues<Severity>().ToDictionary(s => s.ToString(), s => openBugs.Count(b => b.Severity == s));
        bySeverity["None"] = openBugs.Count(b => b.Severity is null);
        var stories = tickets.Where(t => t.Type == TicketType.Story).ToList();

        var run = await db.TestRuns.Where(r => r.MilestoneId == milestoneId).OrderByDescending(r => r.CreatedAt).FirstOrDefaultAsync(ct);
        var progress = run is null ? null : QaMath.Progress(await db.TestResults.Where(x => x.RunId == run.Id).Select(x => x.Status).ToListAsync(ct));
        var critical = openBugs.Count(b => b.Severity is Severity.Critical or Severity.Blocker);
        var high = openBugs.Count(b => b.Severity == Severity.Major);
        var ticketIds = db.Tickets.Where(t => t.MilestoneId == milestoneId).Select(t => t.Id);
        var prIds = db.GitLinks.Where(l => l.Kind == "pr" && ticketIds.Contains(l.TicketId)).Select(l => l.ItemId);
        var openPrs = await db.GitPullRequests.CountAsync(p => prIds.Contains(p.Id) && p.State == "open", ct); // FR-15.3
        return Results.Ok(new
        {
            Milestone = new { m.Id, m.Name, m.Type, m.VersionTag, m.TargetDate },
            OpenBugs = bySeverity,
            LatestRun = run is null ? null : new { run.Id, run.Name, run.CreatedAt, Progress = progress },
            Stories = stories.Count,
            StoriesNotVerified = stories.Count(s => !verified.Contains(s.StatusId)),
            OpenPrs = openPrs,
            Verdict = QaMath.Verdict(critical, high, progress?.PassRate, limits.Value),
            Thresholds = limits.Value,
        });
    }

    /// <summary>The result, only if its run is in this project.</summary>
    private static async Task<TestResult?> ResultAsync(Guid projectId, Guid runId, Guid resultId, TicketsDbContext db, CancellationToken ct) =>
        await db.TestRuns.AnyAsync(r => r.Id == runId && r.ProjectId == projectId, ct)
            ? await db.TestResults.FirstOrDefaultAsync(x => x.Id == resultId && x.RunId == runId, ct)
            : null;

    /// <summary>Key and title of linked tickets that still exist.</summary>
    private static async Task<List<StoryRef>> StoriesAsync(List<Guid> ids, string key, TicketsDbContext db, CancellationToken ct) =>
        (await db.Tickets.Where(t => ids.Contains(t.Id)).Select(t => new { t.Id, t.Number, t.Title }).ToListAsync(ct))
            .Select(t => new StoryRef(t.Id, $"{key}-{t.Number}", t.Title)).ToList();

    /// <summary>A linked story.</summary>
    /// <param name="Id">Ticket id.</param>
    /// <param name="Key">Ticket key.</param>
    /// <param name="Title">Ticket title.</param>
    private sealed record StoryRef(Guid Id, string Key, string Title);

    /// <summary>The fields that make a new version when they change.</summary>
    private static string Content(TestCase c) =>
        JsonSerializer.Serialize(new { c.Title, c.Preconditions, c.Steps, c.Expected, c.Priority, c.StoryIds });

    /// <summary>Trims text to a column size.</summary>
    private static string? Cap(string? s, int max) => s is null ? null : s.Length > max ? s[..max] : s;

    /// <summary>Validates the form and copies it onto the case; returns the problem, or null.</summary>
    private static async Task<IResult?> ApplyAsync(TestCase c, CaseRequest req, Guid projectId, TicketsDbContext db, CancellationToken ct)
    {
        if (TicketEndpoints.Blank(req.Title) is not { Length: <= 200 } title)
        {
            return TicketEndpoints.Invalid("title", "Give the case a short title (up to 200 characters).");
        }

        var steps = (req.Steps ?? []).Select(TicketEndpoints.Blank).OfType<string>().ToList();
        if (steps.Count > 50 || steps.Any(s => s.Length > 1000))
        {
            return TicketEndpoints.Invalid("steps", "Use up to 50 steps of up to 1000 characters.");
        }

        if (TicketEndpoints.Blank(req.Expected) is { Length: > 2000 } || TicketEndpoints.Blank(req.Preconditions) is { Length: > 2000 })
        {
            return TicketEndpoints.Invalid("expected", "Keep preconditions and the expected result under 2000 characters each.");
        }

        var tags = (req.Tags ?? []).Select(t => t.Trim().ToLowerInvariant()).Where(t => t.Length is > 0 and <= 40).Distinct().ToList();
        if (tags.Count > 20)
        {
            return TicketEndpoints.Invalid("tags", "Use up to 20 tags.");
        }

        if (req.SuiteId is { } sid && !await db.TestSuites.AnyAsync(s => s.Id == sid && s.ProjectId == projectId, ct))
        {
            return TicketEndpoints.Invalid("suiteId", "Pick a folder of this project.");
        }

        var storyIds = (req.StoryIds ?? []).Distinct().ToList();
        if (storyIds.Count > 20 || await db.Tickets.CountAsync(t => storyIds.Contains(t.Id) && t.ProjectId == projectId, ct) != storyIds.Count)
        {
            return TicketEndpoints.Invalid("storyIds", "Link up to 20 stories of this project.");
        }

        (c.Title, c.SuiteId, c.Preconditions, c.Steps, c.Expected, c.Priority, c.Tags, c.StoryIds) =
            (title, req.SuiteId, TicketEndpoints.Blank(req.Preconditions), steps, TicketEndpoints.Blank(req.Expected), req.Priority ?? Priority.Medium, tags, storyIds);
        return null;
    }
}
