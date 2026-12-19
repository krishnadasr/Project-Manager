using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Platform;
using TestSupport;

namespace Modules.Tickets.Tests;

/// <summary>Week 5 Task 2: My team = the whole manager line below you; a user with no reports sees no team.</summary>
public sealed class DashboardScopesTests(TestApp app) : IClassFixture<TestApp>
{
    [Fact]
    public async Task Main_My_team_counts_direct_and_indirect_reports_with_their_sprint_load()
    {
        var boss = await app.SignUpAsync("Bo Boss", "bo@team.dev", "Team Co");
        var lead = await app.InviteAndJoinAsync(boss, "Lia Lead", "lia@team.dev", OrgRole.Member);
        var dev = await app.InviteAndJoinAsync(boss, "Dan Dev", "dan@team.dev", OrgRole.Member);
        var (leadId, devId) = (await UserIdAsync(lead), await UserIdAsync(dev));
        await boss.PatchAsJsonAsync($"/api/org/members/{leadId}", new { reportsToUserId = await UserIdAsync(boss) });
        await boss.PatchAsJsonAsync($"/api/org/members/{devId}", new { reportsToUserId = leadId });
        var projectId = await TestApp.CreateProjectAsync(boss, "Team work", "TW");
        await boss.PostAsJsonAsync($"/api/projects/{projectId}/members", new { email = "lia@team.dev", role = "Developer" });
        await boss.PostAsJsonAsync($"/api/projects/{projectId}/members", new { email = "dan@team.dev", role = "Developer" });
        await boss.PostAsJsonAsync($"/api/projects/{projectId}/tickets", new { type = "Task", title = "Lead work", assigneeUserId = leadId, points = 3 });
        await boss.PostAsJsonAsync($"/api/projects/{projectId}/tickets", new { type = "Task", title = "Dev work", assigneeUserId = devId, points = 5 });
        await boss.PostAsJsonAsync($"/api/projects/{projectId}/tickets", new { type = "Task", title = "Nobody's" });

        var team = await boss.GetFromJsonAsync<JsonElement>("/api/dashboard?scope=Team");

        Assert.True(team.GetProperty("hasReports").GetBoolean());
        Assert.Equal(2, team.GetProperty("people").GetInt32());
        Assert.Equal(2, team.GetProperty("open").GetInt32());
        Assert.Equal(["Dan Dev", "Lia Lead"], team.GetProperty("workload").EnumerateArray().Select(w => w.GetProperty("name").GetString()).Order());
    }

    [Fact]
    public async Task Edge_someone_with_no_reports_has_no_team_and_sees_nothing_in_it()
    {
        var solo = await app.SignUpAsync("Sol Solo", "sol@team.dev", "Solo Co");
        var projectId = await TestApp.CreateProjectAsync(solo, "Alone", "AL");
        await solo.PostAsJsonAsync($"/api/projects/{projectId}/tickets", new { type = "Task", title = "Mine", assigneeUserId = await UserIdAsync(solo) });

        var team = await solo.GetFromJsonAsync<JsonElement>("/api/dashboard?scope=Team");

        Assert.False(team.GetProperty("hasReports").GetBoolean());
        Assert.Equal((0, 0), (team.GetProperty("people").GetInt32(), team.GetProperty("open").GetInt32()));
        Assert.Empty(team.GetProperty("workload").EnumerateArray());
    }

    internal static async Task<Guid> UserIdAsync(HttpClient client) =>
        (await client.GetFromJsonAsync<JsonElement>("/api/auth/me")).GetProperty("userId").GetGuid();
}
