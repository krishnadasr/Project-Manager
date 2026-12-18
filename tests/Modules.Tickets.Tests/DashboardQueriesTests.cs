using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using TestSupport;

namespace Modules.Tickets.Tests;

/// <summary>FR-8 beta widgets: counts from seeded tickets; an empty project shows zeros; other orgs' projects are 404.</summary>
public sealed class DashboardQueriesTests(TestApp app) : IClassFixture<TestApp>
{
    [Fact]
    public async Task Counts_match_a_seeded_project()
    {
        var pm = await app.SignUpAsync("Dee Pm", "dee@dash.dev", "Dash Co");
        var projectId = await TestApp.CreateProjectAsync(pm, "Portal", "POR");
        var today = DateOnly.FromDateTime(DateTime.UtcNow);
        var a = await CreateAsync(pm, projectId, "Late one", today.AddDays(-2));
        await CreateAsync(pm, projectId, "Due soon", today.AddDays(3));
        await CreateAsync(pm, projectId, "No date", null);
        await pm.PatchAsJsonAsync($"/api/tickets/{a}", new { blockedReason = "Waiting" });

        var d = await pm.GetFromJsonAsync<JsonElement>($"/api/dashboard?scope=Project&projectId={projectId}&today={today:yyyy-MM-dd}");
        Assert.Equal(3, d.GetProperty("open").GetInt32());
        Assert.Equal(1, d.GetProperty("blocked").GetInt32());
        Assert.Equal(1, d.GetProperty("overdue").GetInt32());
        Assert.Equal(1, d.GetProperty("dueThisWeek").GetInt32());
        Assert.Equal(2, d.GetProperty("dueList").GetArrayLength());
        Assert.Equal(3, d.GetProperty("workload")[0].GetProperty("open").GetInt32());
    }

    [Fact]
    public async Task Empty_project_shows_zeros_and_other_orgs_project_is_404()
    {
        var pm = await app.SignUpAsync("Eve Pm", "eve@dash.dev", "Empty Co");
        var projectId = await TestApp.CreateProjectAsync(pm, "Nothing yet", "NIL");
        var d = await pm.GetFromJsonAsync<JsonElement>($"/api/dashboard?scope=Project&projectId={projectId}");
        Assert.Equal((0, 0, 0, 0), (d.GetProperty("open").GetInt32(), d.GetProperty("blocked").GetInt32(), d.GetProperty("overdue").GetInt32(), d.GetProperty("doneThisWeek").GetInt32()));
        Assert.Empty(d.GetProperty("workload").EnumerateArray());

        var other = await app.SignUpAsync("Oz Other", "oz@dash.dev", "Other Co");
        Assert.Equal(HttpStatusCode.NotFound, (await other.GetAsync($"/api/dashboard?scope=Project&projectId={projectId}")).StatusCode);
    }

    private static async Task<Guid> CreateAsync(HttpClient client, Guid projectId, string title, DateOnly? due)
    {
        var res = await client.PostAsJsonAsync($"/api/projects/{projectId}/tickets", new { type = "Task", title, dueDate = due });
        Assert.Equal(HttpStatusCode.Created, res.StatusCode);
        return (await res.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("id").GetGuid();
    }
}
