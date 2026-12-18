using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using TestSupport;

namespace Modules.Tickets.Tests;

public sealed class TicketsTests(TestApp app) : IClassFixture<TestApp>
{
    [Fact]
    public async Task Create_ticket_then_change_status_shows_in_activity()
    {
        var pm = await app.SignUpAsync("Tia Pm", "tia@tix.dev", "Tix Co");
        var projectId = await TestApp.CreateProjectAsync(pm, "Mobile app", "MA");

        var created = await pm.PostAsJsonAsync($"/api/projects/{projectId}/tickets",
            new { type = "Bug", title = "Checkout crashes", priority = "High", points = 3, labels = new[] { "Payments" }, steps = "Tap pay", severity = "Major" });
        Assert.Equal(HttpStatusCode.Created, created.StatusCode);
        var key = (await created.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("key").GetString();
        Assert.Equal("MA-1", key);

        var ticket = await pm.GetFromJsonAsync<JsonElement>($"/api/tickets/{key}");
        Assert.Equal("To do", Status(ticket, ticket.GetProperty("statusId").GetGuid()));
        Assert.Equal("payments", ticket.GetProperty("labels")[0].GetString());
        var inProgress = ticket.GetProperty("statuses").EnumerateArray().First(s => s.GetProperty("name").GetString() == "In progress").GetProperty("id").GetGuid();

        var id = ticket.GetProperty("id").GetGuid();
        var patch = await pm.PatchAsJsonAsync($"/api/tickets/{id}", new { statusId = inProgress });
        Assert.Equal(HttpStatusCode.NoContent, patch.StatusCode);
        await app.DrainOutboxAsync();

        var after = await pm.GetFromJsonAsync<JsonElement>($"/api/tickets/{key}");
        Assert.Equal(inProgress, after.GetProperty("statusId").GetGuid());
        var activity = await pm.GetFromJsonAsync<JsonElement[]>($"/api/tickets/{id}/activity");
        Assert.Equal(["Changed", "Created"], activity!.Select(a => a.GetProperty("kind").GetString()));
        var change = activity![0].GetProperty("changes")[0];
        Assert.Equal(("Status", "To do", "In progress"), (change.GetProperty("field").GetString(), change.GetProperty("from").GetString(), change.GetProperty("to").GetString()));
    }

    [Fact]
    public async Task Concurrent_creates_get_unique_numbers()
    {
        var pm = await app.SignUpAsync("Cy Concurrent", "cy@tix.dev", "Race Co");
        var projectId = await TestApp.CreateProjectAsync(pm, "Race", "RC");

        var responses = await Task.WhenAll(Enumerable.Range(1, 20).Select(i =>
            pm.PostAsJsonAsync($"/api/projects/{projectId}/tickets", new { type = "Task", title = $"Task {i}" })));

        Assert.All(responses, r => Assert.Equal(HttpStatusCode.Created, r.StatusCode));
        var keys = await Task.WhenAll(responses.Select(async r => (await r.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("key").GetString()));
        Assert.Equal(Enumerable.Range(1, 20).Select(n => $"RC-{n}").Order(), keys.Order());
    }

    private static string? Status(JsonElement ticket, Guid id) =>
        ticket.GetProperty("statuses").EnumerateArray().First(s => s.GetProperty("id").GetGuid() == id).GetProperty("name").GetString();
}
