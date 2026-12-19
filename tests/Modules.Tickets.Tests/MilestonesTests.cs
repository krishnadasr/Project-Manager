using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using TestSupport;

namespace Modules.Tickets.Tests;

/// <summary>Week 8 Task 2 (FR-3.4): milestones and releases with progress; the ticket field; Missed by date.</summary>
public sealed class MilestonesTests(TestApp app) : IClassFixture<TestApp>
{
    [Fact]
    public async Task Main_release_shows_progress_overdue_and_open_bugs_of_its_tickets()
    {
        var pm = await app.SignUpAsync("Rae Pm", "rae@mile.dev", "Mile Co");
        var projectId = await TestApp.CreateProjectAsync(pm, "Release", "REL");
        var today = DateOnly.FromDateTime(DateTime.UtcNow);
        var created = await pm.PostAsJsonAsync($"/api/projects/{projectId}/milestones", new { name = "v2.1", type = "Release", versionTag = "v2.1.0", targetDate = today.AddDays(14), status = "Active" });
        Assert.Equal(HttpStatusCode.Created, created.StatusCode);
        var milestoneId = (await created.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("id").GetGuid();

        var done = await CreateAsync(pm, projectId, new { type = "Story", title = "Done one", points = 5, milestoneId });
        await CreateAsync(pm, projectId, new { type = "Bug", title = "Late bug", points = 2, dueDate = today.AddDays(-1), milestoneId });
        var later = await CreateAsync(pm, projectId, new { type = "Task", title = "Joins later" });
        Assert.Equal(HttpStatusCode.NoContent, (await pm.PatchAsJsonAsync($"/api/tickets/{later}", new { milestoneId })).StatusCode);
        var doneStatus = (await pm.GetFromJsonAsync<JsonElement>($"/api/projects/{projectId}")).GetProperty("statuses").EnumerateArray()
            .First(s => s.GetProperty("category").GetString() == "Done").GetProperty("id").GetGuid();
        await pm.PatchAsJsonAsync($"/api/tickets/{done}", new { statusId = doneStatus });

        var detail = await pm.GetFromJsonAsync<JsonElement>($"/api/projects/{projectId}/milestones/{milestoneId}?today={today:yyyy-MM-dd}");
        var m = detail.GetProperty("milestone");
        var p = m.GetProperty("progress");
        Assert.Equal(("Active", "v2.1.0"), (m.GetProperty("status").GetString(), m.GetProperty("versionTag").GetString()));
        Assert.Equal((3, 1, 7m, 5m, 1, 1), (p.GetProperty("total").GetInt32(), p.GetProperty("done").GetInt32(), p.GetProperty("totalPoints").GetDecimal(),
            p.GetProperty("donePoints").GetDecimal(), p.GetProperty("overdue").GetInt32(), p.GetProperty("openBugs").GetInt32()));
        Assert.Equal("v2.1", (await pm.GetFromJsonAsync<JsonElement>("/api/tickets/REL-1")).GetProperty("milestone").GetProperty("name").GetString());
    }

    [Fact]
    public async Task Edge_a_milestone_past_its_date_shows_missed_and_another_projects_milestone_is_refused()
    {
        var pm = await app.SignUpAsync("Mo Pm", "mo@mile.dev", "Missed Co");
        var a = await TestApp.CreateProjectAsync(pm, "A", "AAA");
        var b = await TestApp.CreateProjectAsync(pm, "B", "BBB");
        var today = DateOnly.FromDateTime(DateTime.UtcNow);
        var res = await pm.PostAsJsonAsync($"/api/projects/{a}/milestones", new { name = "Beta", targetDate = today.AddDays(-2) });
        var id = (await res.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("id").GetGuid();

        var list = await pm.GetFromJsonAsync<JsonElement[]>($"/api/projects/{a}/milestones?today={today:yyyy-MM-dd}");
        Assert.Equal("Missed", list![0].GetProperty("status").GetString());
        Assert.Equal(HttpStatusCode.BadRequest, (await pm.PostAsJsonAsync($"/api/projects/{b}/tickets", new { type = "Task", title = "Wrong", milestoneId = id })).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await pm.PutAsJsonAsync($"/api/projects/{a}/milestones/{id}", new { name = "Beta", status = "Missed" })).StatusCode);
    }

    private static async Task<Guid> CreateAsync(HttpClient client, Guid projectId, object body)
    {
        var res = await client.PostAsJsonAsync($"/api/projects/{projectId}/tickets", body);
        Assert.True(res.StatusCode == HttpStatusCode.Created, await res.Content.ReadAsStringAsync());
        return (await res.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("id").GetGuid();
    }
}
