using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Platform;
using TestSupport;

namespace Modules.Tickets.Tests;

/// <summary>Week 11 required tests: search ranking (main) and calendar drag by a Viewer (edge). The rest are in TEST-PLAN (Milestone 3).</summary>
public sealed class Week11SearchViewsTests(TestApp app) : IClassFixture<TestApp>
{
    [Fact]
    public async Task Search_ranking_exact_key_first_and_title_matches_before_description_only()
    {
        var pm = await app.SignUpAsync("Rae Rank", "rae@rank11.dev", "Rank");
        var prj = await TestApp.CreateProjectAsync(pm, "Product", "PRJ");
        for (var i = 1; i <= 11; i++)
        {
            await TicketAsync(pm, prj, $"Story {i}", i == 3 ? "Mentions PRJ-12 and a login bug in passing" : null);
        }

        await TicketAsync(pm, prj, "Payment page");                                      // PRJ-12
        await TicketAsync(pm, prj, "Fix the login bug on Safari");                     // PRJ-13: both words in the title
        await TicketAsync(pm, prj, "Profile settings", "Users report a login bug here"); // PRJ-14: description only

        var key = await HitsAsync(pm, "PRJ-12");
        Assert.Equal("PRJ-12", key[0]);

        var words = await HitsAsync(pm, "login bug");
        Assert.True(words.IndexOf("PRJ-13") < words.IndexOf("PRJ-14"), string.Join(",", words));
        Assert.True(words.IndexOf("PRJ-13") < words.IndexOf("PRJ-3"), string.Join(",", words));
        Assert.Equal("PRJ-13", words[0]);
    }

    [Fact]
    public async Task Calendar_drag_edge_a_Viewer_changing_a_due_date_gets_403_and_the_date_stays()
    {
        var pm = await app.SignUpAsync("Cal Pm", "cal@cal11.dev", "Calendar");
        var prj = await TestApp.CreateProjectAsync(pm, "Cal", "CAL");
        var ticket = await TicketAsync(pm, prj, "Ship it");
        Assert.Equal(HttpStatusCode.NoContent, (await pm.PatchAsJsonAsync($"/api/tickets/{ticket}", new { dueDate = "2027-01-10" })).StatusCode);
        var viewer = await app.InviteAndJoinAsync(pm, "Val Viewer", "val@cal11.dev", OrgRole.Member);
        await pm.PostAsJsonAsync($"/api/projects/{prj}/members", new { email = "val@cal11.dev", role = "Viewer" });
        await app.DrainOutboxAsync();

        var res = await viewer.PatchAsJsonAsync($"/api/tickets/{ticket}", new { dueDate = "2027-01-15" });

        Assert.Equal(HttpStatusCode.Forbidden, res.StatusCode);
        var row = (await pm.GetFromJsonAsync<JsonElement[]>($"/api/projects/{prj}/tickets"))!.Single();
        Assert.Equal("2027-01-10", row.GetProperty("dueDate").GetString());
    }

    private static async Task<List<string>> HitsAsync(HttpClient client, string q)
    {
        var res = await client.GetFromJsonAsync<JsonElement>($"/api/search?q={Uri.EscapeDataString(q)}&types=ticket&limit=20");
        return [.. res.GetProperty("groups").EnumerateArray().SelectMany(g => g.GetProperty("hits").EnumerateArray()).Select(h => h.GetProperty("ref").GetString()!)];
    }

    private static async Task<Guid> TicketAsync(HttpClient client, Guid projectId, string title, string? description = null)
    {
        var res = await client.PostAsJsonAsync($"/api/projects/{projectId}/tickets", new { type = "Task", title, description });
        Assert.Equal(HttpStatusCode.Created, res.StatusCode);
        return (await res.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("id").GetGuid();
    }
}
