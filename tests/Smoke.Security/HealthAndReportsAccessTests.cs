using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Platform;
using TestSupport;

namespace Smoke.Security;

/// <summary>Week 5: My reports is the manager line on the server, and health never crosses orgs.</summary>
public sealed class HealthAndReportsAccessTests(TestApp app) : IClassFixture<TestApp>
{
    [Fact]
    public async Task My_reports_shows_only_direct_reports()
    {
        var boss = await app.SignUpAsync("Max Boss", "max@rep.dev", "Reports Co");
        var lead = await app.InviteAndJoinAsync(boss, "Liv Lead", "liv@rep.dev", OrgRole.Member);
        var dev = await app.InviteAndJoinAsync(boss, "Dex Dev", "dex@rep.dev", OrgRole.Member);
        var (leadId, devId) = (await UserIdAsync(lead), await UserIdAsync(dev));
        await boss.PatchAsJsonAsync($"/api/org/members/{leadId}", new { reportsToUserId = await UserIdAsync(boss) });
        await boss.PatchAsJsonAsync($"/api/org/members/{devId}", new { reportsToUserId = leadId });
        var projectId = await TestApp.CreateProjectAsync(boss, "Reports work", "RW");
        await boss.PostAsJsonAsync($"/api/projects/{projectId}/members", new { email = "liv@rep.dev", role = "Developer" });
        await boss.PostAsJsonAsync($"/api/projects/{projectId}/members", new { email = "dex@rep.dev", role = "Developer" });
        await boss.PostAsJsonAsync($"/api/projects/{projectId}/tickets", new { type = "Task", title = "Lead's", assigneeUserId = leadId });
        await boss.PostAsJsonAsync($"/api/projects/{projectId}/tickets", new { type = "Task", title = "Dev's", assigneeUserId = devId });

        var reports = await boss.GetFromJsonAsync<JsonElement>("/api/dashboard?scope=Reports");
        Assert.Equal(1, reports.GetProperty("open").GetInt32());
        Assert.Equal(leadId, Assert.Single(reports.GetProperty("workload").EnumerateArray()).GetProperty("userId").GetGuid());

        // The developer manages nobody: their Reports scope is empty, not the boss's.
        Assert.Equal(0, (await dev.GetFromJsonAsync<JsonElement>("/api/dashboard?scope=Reports")).GetProperty("open").GetInt32());
    }

    [Fact]
    public async Task Org_B_cannot_read_org_A_health()
    {
        var a = await app.SignUpAsync("Ada Ha", "ada@health.dev", "Health A");
        var b = await app.SignUpAsync("Bob Hb", "bob@health.dev", "Health B");
        var aProject = await TestApp.CreateProjectAsync(a, "A health", "AH");

        var own = await a.GetFromJsonAsync<JsonElement>($"/api/projects/{aProject}/health");
        Assert.Equal("NoData", own.GetProperty("band").GetString());
        Assert.Equal(HttpStatusCode.NotFound, (await b.GetAsync($"/api/projects/{aProject}/health")).StatusCode);
        var portfolio = await b.GetFromJsonAsync<JsonElement>("/api/dashboard?scope=Portfolio");
        Assert.DoesNotContain(portfolio.GetProperty("projectRows").EnumerateArray(), p => p.GetProperty("id").GetGuid() == aProject);
    }

    private static async Task<Guid> UserIdAsync(HttpClient client) =>
        (await client.GetFromJsonAsync<JsonElement>("/api/auth/me")).GetProperty("userId").GetGuid();
}
