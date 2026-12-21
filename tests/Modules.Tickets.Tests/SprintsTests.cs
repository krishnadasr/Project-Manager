using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Platform;
using TestSupport;

namespace Modules.Tickets.Tests;

/// <summary>Backlog, sprint lifecycle, burndown and point-scale flags (FR-5, FR-3.8).</summary>
public sealed class SprintsTests(TestApp app) : IClassFixture<TestApp>
{
    [Fact]
    public async Task Plan_start_and_burn_down_a_sprint()
    {
        var pm = await app.SignUpAsync("Bea Burn", "bea@burn.dev", "Burn Co");
        var projectId = await TestApp.CreateProjectAsync(pm, "Burner", "BRN");
        var a = await CreateAsync(pm, projectId, "Login", 5);
        var b = await CreateAsync(pm, projectId, "Logout", 3);
        await CreateAsync(pm, projectId, "Later", 2);

        var today = app.Clock.TodayIn("Asia/Kolkata"); // the project's day, not the UTC date
        var created = await pm.PostAsJsonAsync($"/api/projects/{projectId}/sprints", new { startDate = today, endDate = today.AddDays(13) });
        Assert.Equal(HttpStatusCode.Created, created.StatusCode);
        var sprint = await created.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal("Sprint 1", sprint.GetProperty("name").GetString());
        var sprintId = sprint.GetProperty("id").GetGuid();
        foreach (var t in new[] { a, b })
        {
            Assert.Equal(HttpStatusCode.NoContent, (await pm.PatchAsJsonAsync($"/api/tickets/{t}", new { sprintId })).StatusCode);
        }

        var backlog = await pm.GetFromJsonAsync<JsonElement>($"/api/projects/{projectId}/backlog");
        var planned = backlog.GetProperty("sprints")[0];
        Assert.Equal(8m, planned.GetProperty("points").GetDecimal());
        Assert.Equal(["Later"], backlog.GetProperty("backlog").EnumerateArray().Select(t => t.GetProperty("title").GetString()));

        Assert.Equal(HttpStatusCode.NoContent, (await pm.PostAsync($"/api/projects/{projectId}/sprints/{sprintId}/start", null)).StatusCode);
        var done = (await pm.GetFromJsonAsync<JsonElement>($"/api/projects/{projectId}")).GetProperty("statuses").EnumerateArray().Last().GetProperty("id").GetGuid();
        Assert.Equal(HttpStatusCode.NoContent, (await pm.PatchAsJsonAsync($"/api/tickets/{a}", new { statusId = done })).StatusCode);
        await app.DrainOutboxAsync();

        var active = await pm.GetFromJsonAsync<JsonElement>($"/api/projects/{projectId}/sprints/active");
        Assert.Equal(8m, active.GetProperty("committed").GetDecimal());
        Assert.Equal(5m, active.GetProperty("done").GetDecimal());
        Assert.Equal(3m, active.GetProperty("remaining").GetDecimal());
        var days = active.GetProperty("days").EnumerateArray().ToList();
        Assert.Equal(0m, days[^1].GetProperty("ideal").GetDecimal()); // ideal line reaches zero on the last day
        // Day 1 (today): the actual line shows the snapshot written from the ticket event; future days stay empty.
        Assert.Equal(3m, days[0].GetProperty("actual").GetDecimal());
        Assert.Equal(JsonValueKind.Null, days[1].GetProperty("actual").ValueKind);
    }

    [Fact]
    public async Task Completing_with_the_ask_rule_needs_a_choice_and_scale_change_flags_old_points()
    {
        var pm = await app.SignUpAsync("Asa Ask", "asa@ask.dev", "Ask Co");
        var projectId = await TestApp.CreateProjectAsync(pm, "Asker", "ASK");
        var open = await CreateAsync(pm, projectId, "Unfinished", 13);
        var sprintId = (await (await pm.PostAsJsonAsync($"/api/projects/{projectId}/sprints", new { })).Content.ReadFromJsonAsync<JsonElement>()).GetProperty("id").GetGuid();
        await pm.PatchAsJsonAsync($"/api/tickets/{open}", new { sprintId });
        await pm.PostAsync($"/api/projects/{projectId}/sprints/{sprintId}/start", null);

        // Default rule is Ask: no choice → 400 and the sprint stays active.
        Assert.Equal(HttpStatusCode.BadRequest, (await pm.PostAsJsonAsync($"/api/projects/{projectId}/sprints/{sprintId}/complete", new { })).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await pm.GetAsync($"/api/projects/{projectId}/sprints/active")).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await pm.PostAsJsonAsync($"/api/projects/{projectId}/sprints/{sprintId}/complete", new { carryOver = "Backlog" })).StatusCode);

        // T-shirt has no 13: the value is kept and flagged.
        await pm.PutAsJsonAsync($"/api/projects/{projectId}/estimation", new { estimates = "PointsAndHours", pointScale = "TShirt" });
        var row = (await pm.GetFromJsonAsync<JsonElement>($"/api/projects/{projectId}/backlog")).GetProperty("backlog")[0];
        Assert.Equal(13m, row.GetProperty("points").GetDecimal());
        Assert.True(row.GetProperty("offScale").GetBoolean());
        Assert.Equal(HttpStatusCode.NoContent, (await pm.GetAsync($"/api/projects/{projectId}/sprints/active")).StatusCode);
    }

    private static async Task<Guid> CreateAsync(HttpClient client, Guid projectId, string title, decimal points)
    {
        var res = await client.PostAsJsonAsync($"/api/projects/{projectId}/tickets", new { type = "Task", title, points });
        Assert.Equal(HttpStatusCode.Created, res.StatusCode);
        return (await res.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("id").GetGuid();
    }
}
