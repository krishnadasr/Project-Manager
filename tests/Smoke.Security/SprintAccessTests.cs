using System.Net;
using System.Net.Http.Json;
using Platform;
using TestSupport;

namespace Smoke.Security;

/// <summary>Week 3: sprint settings and planning are checked on the server; backlogs never cross orgs.</summary>
public sealed class SprintAccessTests(TestApp app) : IClassFixture<TestApp>
{
    private static readonly object Settings = new
    {
        sprintLengthWeeks = 1, sprintStartDay = "Monday", workingDays = new[] { "Monday" }, sprintNamePattern = "S{n}", carryOver = "Backlog",
    };

    [Theory]
    [InlineData("Developer")]
    [InlineData("Viewer")]
    public async Task Developer_and_viewer_read_sprint_settings_and_backlog_but_cannot_change_them(string role)
    {
        var owner = await app.SignUpAsync("Ola Owner", $"ola-{role}@sa.dev", $"Sprint Access {role}");
        var projectId = await TestApp.CreateProjectAsync(owner, "Guarded", "GRD");
        var member = await app.InviteAndJoinAsync(owner, "Mem Ber", $"mem-{role}@sa.dev", OrgRole.Member);
        await owner.PostAsJsonAsync($"/api/projects/{projectId}/members", new { email = $"mem-{role}@sa.dev", role });

        Assert.Equal(HttpStatusCode.OK, (await member.GetAsync($"/api/projects/{projectId}")).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await member.GetAsync($"/api/projects/{projectId}/backlog")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await member.PutAsJsonAsync($"/api/projects/{projectId}/sprint-settings", Settings)).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await member.PutAsJsonAsync($"/api/projects/{projectId}/estimation", new { estimates = "HoursOnly", pointScale = "Linear" })).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await member.PostAsJsonAsync($"/api/projects/{projectId}/sprints", new { })).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, (await owner.PutAsJsonAsync($"/api/projects/{projectId}/sprint-settings", Settings)).StatusCode);
    }

    [Fact]
    public async Task Org_A_cannot_see_or_plan_org_B_sprints()
    {
        var a = await app.SignUpAsync("Ann Sa", "ann@spa.dev", "Sprint A");
        var b = await app.SignUpAsync("Ben Sb", "ben@spb.dev", "Sprint B");
        var bProject = await TestApp.CreateProjectAsync(b, "B plans", "BP");
        var sprint = await (await b.PostAsJsonAsync($"/api/projects/{bProject}/sprints", new { })).Content.ReadFromJsonAsync<System.Text.Json.JsonElement>();
        var sprintId = sprint.GetProperty("id").GetGuid();

        Assert.Equal(HttpStatusCode.NotFound, (await a.GetAsync($"/api/projects/{bProject}/backlog")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await a.GetAsync($"/api/projects/{bProject}/sprints")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await a.GetAsync($"/api/projects/{bProject}/sprints/active")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await a.PostAsync($"/api/projects/{bProject}/sprints/{sprintId}/start", null)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await a.PutAsJsonAsync($"/api/projects/{bProject}/sprint-settings", Settings)).StatusCode);
    }
}
