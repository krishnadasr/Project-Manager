using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Platform;
using TestSupport;

namespace Smoke.Security;

/// <summary>Week 8: bulk edit checks every ticket on its own; private to-dos are readable by their owner only (FR-9.5).</summary>
public sealed class Week8AccessTests(TestApp app) : IClassFixture<TestApp>
{
    [Fact]
    public async Task Bulk_edit_changes_only_tickets_the_caller_may_edit_and_says_why_the_rest_were_skipped()
    {
        var pm = await app.SignUpAsync("Bea Bulk", "bea@bulk.dev", "Bulk Co");
        var web = await TestApp.CreateProjectAsync(pm, "Web", "WEB");
        var ops = await TestApp.CreateProjectAsync(pm, "Ops", "OPS");
        var dev = await app.InviteAndJoinAsync(pm, "Dov Dev", "dov@bulk.dev", OrgRole.Member);
        await pm.PostAsJsonAsync($"/api/projects/{web}/members", new { email = "dov@bulk.dev", role = "Developer" });
        await pm.PostAsJsonAsync($"/api/projects/{ops}/members", new { email = "dov@bulk.dev", role = "Viewer" });
        var ids = new List<Guid>();
        foreach (var (project, title) in new[] { (web, "A"), (web, "B"), (web, "C"), (ops, "D"), (ops, "E") })
        {
            var res = await pm.PostAsJsonAsync($"/api/projects/{project}/tickets", new { type = "Task", title });
            ids.Add((await res.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("id").GetGuid());
        }

        var bulk = await dev.PostAsJsonAsync("/api/tickets/bulk", new { ids, changes = new { priority = "High", labels = new[] { "q1" } } });

        Assert.Equal(HttpStatusCode.OK, bulk.StatusCode);
        var body = await bulk.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal(3, body.GetProperty("changed").GetInt32());
        var skipped = body.GetProperty("skipped").EnumerateArray().ToList();
        Assert.Equal(["OPS-1", "OPS-2"], skipped.Select(s => s.GetProperty("key").GetString()).Order());
        Assert.All(skipped, s => Assert.Contains("permission", s.GetProperty("reason").GetString()));
        var opsRows = await pm.GetFromJsonAsync<JsonElement[]>($"/api/projects/{ops}/tickets");
        Assert.All(opsRows!, r => Assert.Equal("Medium", r.GetProperty("priority").GetString()));
        var webRows = await pm.GetFromJsonAsync<JsonElement[]>($"/api/projects/{web}/tickets");
        Assert.All(webRows!, r => Assert.Equal("High", r.GetProperty("priority").GetString()));

        // Edge: fields outside the bulk list are refused as a whole.
        Assert.Equal(HttpStatusCode.BadRequest, (await dev.PostAsJsonAsync("/api/tickets/bulk", new { ids, changes = new { title = "x" } })).StatusCode);
    }

    [Fact]
    public async Task A_private_todo_is_invisible_to_the_manager_the_org_admin_and_the_dashboard()
    {
        var owner = await app.SignUpAsync("Ola Owner", "ola@todo.dev", "Todo Co");
        var admin = await app.InviteAndJoinAsync(owner, "Ari Admin", "ari@todo.dev", OrgRole.Admin);
        var manager = await app.InviteAndJoinAsync(owner, "Max Manager", "max@todo.dev", OrgRole.Member);
        var dev = await app.InviteAndJoinAsync(owner, "Dee Dev", "dee@todo.dev", OrgRole.Member);
        var (managerId, devId) = (await UserIdAsync(manager), await UserIdAsync(dev));
        await owner.PatchAsJsonAsync($"/api/org/members/{devId}", new { reportsToUserId = managerId });
        var project = await TestApp.CreateProjectAsync(owner, "Core", "COR");
        await owner.PostAsJsonAsync($"/api/projects/{project}/members", new { email = "max@todo.dev", role = "ProjectManager" });
        await owner.PostAsJsonAsync($"/api/projects/{project}/members", new { email = "dee@todo.dev", role = "Developer" });

        var created = await dev.PostAsJsonAsync("/api/todos", new { title = "Secret interview prep" });
        Assert.Equal(HttpStatusCode.Created, created.StatusCode);
        var todoId = (await created.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("id").GetGuid();
        Assert.Contains("Secret interview prep", await dev.GetStringAsync("/api/my-day"));

        foreach (var (who, client) in new[] { ("manager", manager), ("org admin", admin), ("owner", owner) })
        {
            foreach (var url in new[] { "/api/todos", "/api/my-day", "/api/dashboard?scope=Team", "/api/dashboard?scope=Portfolio", "/api/dashboard?scope=Mine", $"/api/dashboard?scope=Project&projectId={project}" })
            {
                var body = await client.GetStringAsync(url);
                Assert.False(body.Contains("Secret interview prep") || body.Contains(todoId.ToString()), $"{who} sees the to-do at {url}");
            }

            Assert.Equal(HttpStatusCode.NotFound, (await client.PatchAsJsonAsync($"/api/todos/{todoId}", new { title = "Hijacked" })).StatusCode);
            Assert.Equal(HttpStatusCode.NotFound, (await client.DeleteAsync($"/api/todos/{todoId}")).StatusCode);
        }

        // Search (FR-11) arrives in Week 11; its own test must add to-dos to this list.
        Assert.Equal("Secret interview prep", (await dev.GetFromJsonAsync<JsonElement[]>("/api/todos"))!.Single().GetProperty("title").GetString());
    }

    private static async Task<Guid> UserIdAsync(HttpClient client) =>
        (await client.GetFromJsonAsync<JsonElement>("/api/auth/me")).GetProperty("userId").GetGuid();
}
