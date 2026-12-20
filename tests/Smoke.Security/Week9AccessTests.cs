using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Platform;
using TestSupport;

namespace Smoke.Security;

/// <summary>Week 9: QA permissions on the server, QA tenant isolation, and private to-dos never reaching a standup.</summary>
public sealed class Week9AccessTests(TestApp app) : IClassFixture<TestApp>
{
    [Fact]
    public async Task Developer_can_view_but_not_edit_test_cases_and_Viewer_cannot_create_runs()
    {
        var pm = await app.SignUpAsync("Pam Pm", "pam@qa-acl.dev", "QA ACL");
        var projectId = await TestApp.CreateProjectAsync(pm, "Acl", "ACL");
        var dev = await JoinAsync(pm, projectId, "dev@qa-acl.dev", "Developer");
        var viewer = await JoinAsync(pm, projectId, "vic@qa-acl.dev", "Viewer");
        var qa = $"/api/projects/{projectId}/qa";
        var caseId = await Id(await pm.PostAsJsonAsync($"{qa}/cases", new { title = "Login", steps = new[] { "Sign in" } }));

        Assert.Equal(HttpStatusCode.OK, (await dev.GetAsync($"{qa}/cases/{caseId}")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await dev.PutAsJsonAsync($"{qa}/cases/{caseId}", new { title = "Hacked" })).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await dev.PostAsJsonAsync($"{qa}/cases", new { title = "Mine" })).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await viewer.PostAsJsonAsync($"{qa}/runs", new { name = "Sneaky" })).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await viewer.GetAsync($"{qa}/runs")).StatusCode);
    }

    [Fact]
    public async Task Org_B_cannot_read_or_change_org_A_runs()
    {
        var a = await app.SignUpAsync("Ann A", "ann@qa-a.dev", "QA A");
        var aProject = await TestApp.CreateProjectAsync(a, "A", "AA");
        await Id(await a.PostAsJsonAsync($"/api/projects/{aProject}/qa/cases", new { title = "Secret case" }));
        var run = await Id(await a.PostAsJsonAsync($"/api/projects/{aProject}/qa/runs", new { name = "Secret run" }));
        var b = await app.SignUpAsync("Ben B", "ben@qa-b.dev", "QA B");
        var bProject = await TestApp.CreateProjectAsync(b, "B", "BB");

        Assert.Equal(HttpStatusCode.NotFound, (await b.GetAsync($"/api/projects/{aProject}/qa/runs/{run}")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await b.GetAsync($"/api/projects/{bProject}/qa/runs/{run}")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await b.DeleteAsync($"/api/projects/{bProject}/qa/runs/{run}")).StatusCode);
        Assert.DoesNotContain(run.ToString(), await (await b.GetAsync($"/api/projects/{bProject}/qa/runs")).Content.ReadAsStringAsync());
    }

    [Fact]
    public async Task Private_todos_never_reach_the_standup_draft_or_the_team_standup_page()
    {
        var pm = await app.SignUpAsync("Sam Pm", "sam@standup.dev", "Standup Co");
        var me = (await pm.GetFromJsonAsync<JsonElement>("/api/auth/me")).GetProperty("userId").GetGuid();
        var projectId = await TestApp.CreateProjectAsync(pm, "Daily", "DLY");
        var today = DateOnly.FromDateTime(DateTime.UtcNow);
        await pm.PostAsJsonAsync($"/api/projects/{projectId}/tickets", new { type = "Task", title = "Public work", assigneeUserId = me, dueDate = today });
        var todo = await Id(await pm.PostAsJsonAsync("/api/todos", new { title = "SECRET dentist", dueDate = today }));
        await pm.PutAsJsonAsync($"/api/my-day/items/{todo}?today={today:yyyy-MM-dd}", new { bucket = "Today" });

        var draft = await (await pm.GetAsync($"/api/standup/draft?today={today:yyyy-MM-dd}")).Content.ReadAsStringAsync();
        Assert.DoesNotContain("SECRET", draft);
        Assert.True(draft.Contains("DLY-1 Public work"), draft); // due today → Today bucket → Next; the to-do sits there too but is never read
        Assert.Equal(HttpStatusCode.NoContent, (await pm.PutAsJsonAsync($"/api/standup?today={today:yyyy-MM-dd}", new { done = "Shipped DLY-1", next = "Reviews" })).StatusCode);

        var page = await (await pm.GetAsync($"/api/projects/{projectId}/standup?day={today:yyyy-MM-dd}")).Content.ReadAsStringAsync();
        Assert.DoesNotContain("SECRET", page);
        Assert.Contains("Sam Pm", page);
    }

    private async Task<HttpClient> JoinAsync(HttpClient pm, Guid projectId, string email, string role)
    {
        var client = await app.InviteAndJoinAsync(pm, email.Split('@')[0], email, OrgRole.Member);
        await pm.PostAsJsonAsync($"/api/projects/{projectId}/members", new { email, role });
        return client;
    }

    private static async Task<Guid> Id(HttpResponseMessage res)
    {
        Assert.True(res.IsSuccessStatusCode, $"{res.RequestMessage?.RequestUri} → {(int)res.StatusCode} {await res.Content.ReadAsStringAsync()}");
        return (await res.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("id").GetGuid();
    }
}
