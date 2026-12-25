using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.RegularExpressions;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;
using Platform;
using TestSupport;

namespace Smoke.Security;

/// <summary>
/// Milestone 2: walks EVERY mapped /api route (read from the app's endpoint table, so a new endpoint can't be missed)
/// with org A's ids, as a user of org B and as a project Viewer.
/// </summary>
public sealed class EndpointWalkTests(TestApp app) : IClassFixture<TestApp>
{
    /// <summary>Routes that take no org data id (auth, invite tokens, health) or are per-user and checked elsewhere.</summary>
    private static readonly string[] NotOrgScoped =
    [
        "/api/auth/", "/api/invites/{token}", "/api/health",
        "/api/notifications/{id:guid}/read", // per-user row; another user's id changes nothing (NotificationsTests)
        "/api/public/", "/api/me/", "/api/admin/inbox", // visitor forms, the user's own data, operator inbox (PersonalDataTests, MarketingFormsTests)
        "/api/my-day/items/", // per-user plan row; another user's id only plans for the caller (PrivateTodoTests)
    ];

    /// <summary>Writes a project Viewer may do: their own star, and watching a ticket they can see.</summary>
    // Personal state: a star, a watch, a private saved view (sharing one is still refused: Week11AccessTests).
    private static readonly string[] ViewerMayWrite = ["/star", "/watch", "/views"];

    // Reads only a project manager may make (they ask GitHub for the org installation's repos).
    // Exports and imports are the manager's too; the assignee picker is for people who can assign.
    private static readonly string[] ManagerOnlyReads = ["/integrations/github/available", "/exports", "/download", "/imports", "/assignees"];

    private static long _nextInstallation = 9000;

    [Fact]
    public async Task Org_B_gets_404_on_every_route_that_takes_an_org_A_id_and_sees_none_of_org_A_in_lists()
    {
        var a = await SeedAsync("walk-a");
        var b = await app.SignUpAsync("Ben Walker", "ben@walk-b.dev", "Walk B");
        var bProject = await TestApp.CreateProjectAsync(b, "B walk", "BW");

        var failures = new List<string>();
        foreach (var (method, pattern) in Routes())
        {
            if (NotOrgScoped.Any(pattern.StartsWith) || NotOrgScoped.Contains(pattern))
            {
                continue;
            }

            if (!Regex.IsMatch(pattern, @"\{"))
            {
                // No id: the list must not contain any of org A's ids.
                if (method == "GET")
                {
                    var body = await (await b.GetAsync(pattern)).Content.ReadAsStringAsync();
                    failures.AddRange(a.Ids.Values.Where(id => body.Contains(id, StringComparison.OrdinalIgnoreCase)).Select(id => $"GET {pattern} leaks {id}"));
                }

                continue;
            }

            // 1) org A's project id; 2) org B's own project with org A's child ids (object-level check).
            foreach (var projectId in pattern.Contains("{projectId") && pattern.Count(c => c == '{') > 1 ? new[] { a.Ids["projectId"], bProject.ToString() } : [a.Ids["projectId"]])
            {
                var url = Fill(pattern, a.Ids, projectId);
                var res = await Send(b, method, url);
                if (res.StatusCode != HttpStatusCode.NotFound)
                {
                    failures.Add($"{method} {url} ({pattern}) → {(int)res.StatusCode}");
                }
            }
        }

        Assert.True(failures.Count == 0, string.Join('\n', failures));
    }

    [Fact]
    public async Task A_project_Viewer_gets_403_on_every_write_and_200_on_reads()
    {
        var a = await SeedAsync("walk-v");
        var viewer = await app.InviteAndJoinAsync(a.Owner, "Vic Walker", "vic@walk-v.dev", OrgRole.Member);
        await a.Owner.PostAsJsonAsync($"/api/projects/{a.Ids["projectId"]}/members", new { email = "vic@walk-v.dev", role = "Viewer" });

        var failures = new List<string>();
        foreach (var (method, pattern) in Routes())
        {
            var projectScoped = pattern.StartsWith("/api/projects/{projectId") || pattern.StartsWith("/api/tickets/{") || pattern.StartsWith("/api/comments/");
            if (!projectScoped || ViewerMayWrite.Any(pattern.EndsWith))
            {
                continue;
            }

            var url = Fill(pattern, a.Ids, a.Ids["projectId"]);
            var res = await Send(viewer, method, url);
            var expected = method == "GET" && !ManagerOnlyReads.Any(pattern.EndsWith) ? HttpStatusCode.OK : HttpStatusCode.Forbidden;
            if (res.StatusCode != expected && !(method == "GET" && res.StatusCode is HttpStatusCode.NoContent or HttpStatusCode.Redirect))
            {
                failures.Add($"{method} {url} ({pattern}) → {(int)res.StatusCode}, expected {(int)expected}");
            }
        }

        Assert.True(failures.Count == 0, string.Join('\n', failures));
    }

    [Fact]
    public async Task A_Developer_gets_403_on_project_settings_sprints_fields_members_and_archive()
    {
        var a = await SeedAsync("walk-d");
        var dev = await app.InviteAndJoinAsync(a.Owner, "Dee Walker", "dee@walk-d.dev", OrgRole.Member);
        await a.Owner.PostAsJsonAsync($"/api/projects/{a.Ids["projectId"]}/members", new { email = "dee@walk-d.dev", role = "Developer" });
        string[] managerOnly = ["/sprint-settings", "/estimation", "/workflow", "/members", "/archive", "/sprints", "/fields", "/labels"];

        var failures = new List<string>();
        foreach (var (method, pattern) in Routes().Where(r => r.Method != "GET" && r.Pattern.StartsWith("/api/projects/{projectId")))
        {
            var rest = pattern[pattern.IndexOf('}')..];
            if (!managerOnly.Any(rest.Contains) && !(method is "PUT" or "DELETE" && rest == "}"))
            {
                continue;
            }

            var url = Fill(pattern, a.Ids, a.Ids["projectId"]);
            var res = await Send(dev, method, url);
            if (res.StatusCode != HttpStatusCode.Forbidden)
            {
                failures.Add($"{method} {url} ({pattern}) → {(int)res.StatusCode}");
            }
        }

        Assert.True(failures.Count == 0, string.Join('\n', failures));
    }

    private IEnumerable<(string Method, string Pattern)> Routes() =>
        app.Services.GetRequiredService<EndpointDataSource>().Endpoints.OfType<RouteEndpoint>()
            .Where(e => e.RoutePattern.RawText?.StartsWith("/api/") == true)
            .SelectMany(e => (e.Metadata.GetMetadata<IHttpMethodMetadata>()?.HttpMethods ?? []).Select(m => (m, "/" + e.RoutePattern.RawText!.Trim('/'))))
            .Distinct()
            .OrderBy(r => r.Item2);

    private static string Fill(string pattern, Dictionary<string, string> ids, string projectId) =>
        Regex.Replace(pattern, @"\{(\w+)(:[^}]*)?\}", m => m.Groups[1].Value switch
        {
            "projectId" => projectId,
            "id" when pattern.StartsWith("/api/comments") => ids["commentId"],
            "id" when pattern.StartsWith("/api/org/invites") => ids["inviteId"],
            "id" => ids["ticketId"],
            "key" => ids["ticketKey"],
            "memberId" when pattern.StartsWith("/api/org") => ids["userId"],
            "memberId" => ids["memberId"],
            var name => ids[name],
        });

    private static Task<HttpResponseMessage> Send(HttpClient client, string method, string url) =>
        client.SendAsync(new HttpRequestMessage(new HttpMethod(method), url)
        {
            Content = method is "GET" or "DELETE" ? null : JsonContent.Create(new { }),
        });

    /// <summary>One org with one of everything: project, ticket, sprint, field, folder, file attached to the ticket, comment, time entry, invite, milestone, checklist item, link, to-do, QA suite, case, run and result.</summary>
    private async Task<(HttpClient Owner, Dictionary<string, string> Ids)> SeedAsync(string tag)
    {
        var owner = await app.SignUpAsync("Ann Walker", $"ann@{tag}.dev", $"Org {tag}");
        var me = await owner.GetFromJsonAsync<JsonElement>("/api/auth/me");
        var projectId = await TestApp.CreateProjectAsync(owner, "Walked", "WK");
        var ticket = await Json(await owner.PostAsJsonAsync($"/api/projects/{projectId}/tickets", new { type = "Task", title = "Walk me" }));
        var ticketId = ticket.GetProperty("id").GetGuid();
        var sprint = await Json(await owner.PostAsJsonAsync($"/api/projects/{projectId}/sprints", new { }));
        var field = await Json(await owner.PostAsJsonAsync($"/api/projects/{projectId}/fields", new { name = "Env", type = "Text", required = false }));
        var folder = await Json(await owner.PostAsJsonAsync($"/api/projects/{projectId}/drive/folders", new { name = "Specs" }));
        var upload = await Json(await owner.PostAsJsonAsync($"/api/projects/{projectId}/drive/uploads", new { name = "spec.pdf", size = 1000, ticketId }));
        app.Blobs.Put(new Uri(upload.GetProperty("uploadUrl").GetString()!), 1000);
        var fileId = upload.GetProperty("fileId").GetGuid();
        Assert.True((await owner.PostAsync($"/api/projects/{projectId}/drive/files/{fileId}/confirm", null)).IsSuccessStatusCode);
        var comment = await Json(await owner.PostAsJsonAsync($"/api/tickets/{ticketId}/comments", new { body = "Walk note" }));
        var entry = await Json(await owner.PostAsJsonAsync($"/api/tickets/{ticketId}/time", new { minutes = 30, day = DateOnly.FromDateTime(DateTime.UtcNow), note = "w" }));
        Assert.Equal(HttpStatusCode.NoContent, (await owner.PostAsJsonAsync("/api/org/invites", new { email = $"later@{tag}.dev", role = "Member" })).StatusCode);
        var invite = (await owner.GetFromJsonAsync<JsonElement[]>("/api/org/invites"))![0];
        var member = (await owner.GetFromJsonAsync<JsonElement[]>($"/api/projects/{projectId}/members"))![0];
        var milestone = await Json(await owner.PostAsJsonAsync($"/api/projects/{projectId}/milestones", new { name = "Beta" }));
        var item = await Json(await owner.PostAsJsonAsync($"/api/tickets/{ticketId}/checklist", new { text = "Walk the list" }));
        await Json(await owner.PostAsJsonAsync($"/api/projects/{projectId}/tickets", new { type = "Task", title = "Linked" }));
        Assert.Equal(HttpStatusCode.NoContent, (await owner.PostAsJsonAsync($"/api/tickets/{ticketId}/links", new { type = "Relates", key = "WK-2" })).StatusCode);
        var link = (await owner.GetFromJsonAsync<JsonElement>("/api/tickets/WK-1")).GetProperty("links")[0];
        var todo = await Json(await owner.PostAsJsonAsync("/api/todos", new { title = "Private walk" }));
        var suite = await Json(await owner.PostAsJsonAsync($"/api/projects/{projectId}/qa/suites", new { name = "Walk suite" }));
        var testCase = await Json(await owner.PostAsJsonAsync($"/api/projects/{projectId}/qa/cases", new { title = "Walk case", suiteId = suite.GetProperty("id").GetGuid() }));
        var run = await Json(await owner.PostAsJsonAsync($"/api/projects/{projectId}/qa/runs", new { name = "Walk run" }));
        var result = (await owner.GetFromJsonAsync<JsonElement>($"/api/projects/{projectId}/qa/runs/{run.GetProperty("id").GetGuid()}")).GetProperty("results")[0];
        var installation = Interlocked.Increment(ref _nextInstallation);
        await GitHubKit.SeedRepoAsync(app, installation, (installation + 1000).ToString(System.Globalization.CultureInfo.InvariantCulture), projectId);
        var repo = (await owner.GetFromJsonAsync<JsonElement>($"/api/projects/{projectId}/integrations/github")).GetProperty("repos")[0];

        var team = await Json(await owner.PostAsJsonAsync("/api/org/teams", new { name = "Walkers", memberIds = new[] { me.GetProperty("userId").GetGuid() } }));
        var export = await Json(await owner.PostAsJsonAsync($"/api/projects/{projectId}/exports", new { format = "Csv" }));
        var import = await Json(await owner.PostAsJsonAsync($"/api/projects/{projectId}/imports", new { csv = "Title\nImported walk\n" }));
        await app.DrainOutboxAsync();

        return (owner, new Dictionary<string, string>
        {
            ["projectId"] = projectId.ToString(),
            ["ticketId"] = ticketId.ToString(),
            ["ticketKey"] = ticket.GetProperty("key").GetString()!,
            ["sprintId"] = sprint.GetProperty("id").GetString()!,
            ["fieldId"] = field.GetProperty("id").GetString()!,
            ["folderId"] = folder.GetProperty("id").GetString()!,
            ["fileId"] = fileId.ToString(),
            ["commentId"] = comment.GetProperty("id").GetString()!,
            ["entryId"] = entry.GetProperty("id").GetString()!,
            ["inviteId"] = invite.GetProperty("id").GetString()!,
            ["memberId"] = member.GetProperty("id").GetString()!,
            ["userId"] = me.GetProperty("userId").GetString()!,
            ["milestoneId"] = milestone.GetProperty("id").GetString()!,
            ["itemId"] = item.GetProperty("id").GetString()!,
            ["linkId"] = link.GetProperty("id").GetString()!,
            ["todoId"] = todo.GetProperty("id").GetString()!,
            ["suiteId"] = suite.GetProperty("id").GetString()!,
            ["caseId"] = testCase.GetProperty("id").GetString()!,
            ["runId"] = run.GetProperty("id").GetString()!,
            ["resultId"] = result.GetProperty("id").GetString()!,
            ["teamId"] = team.GetProperty("id").GetString()!,
            ["exportId"] = export.GetProperty("id").GetString()!,
            ["importId"] = import.GetProperty("id").GetString()!,
            ["repoId"] = repo.GetProperty("id").GetString()!,
        });
    }

    private static async Task<JsonElement> Json(HttpResponseMessage res)
    {
        Assert.True(res.IsSuccessStatusCode, $"{res.RequestMessage?.RequestUri} → {(int)res.StatusCode} {await res.Content.ReadAsStringAsync()}");
        return await res.Content.ReadFromJsonAsync<JsonElement>();
    }
}
