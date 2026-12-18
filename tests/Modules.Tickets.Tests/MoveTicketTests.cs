using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Platform;
using TestSupport;

namespace Modules.Tickets.Tests;

/// <summary>Board drag-drop: a move is a PATCH of statusId + rank.</summary>
public sealed class MoveTicketTests(TestApp app) : IClassFixture<TestApp>
{
    [Fact]
    public async Task Move_changes_status_and_order()
    {
        var pm = await app.SignUpAsync("Mo Pm", "mo@move.dev", "Move Co");
        var projectId = await TestApp.CreateProjectAsync(pm, "Board", "BRD");
        var a = await CreateAsync(pm, projectId, "First");
        var b = await CreateAsync(pm, projectId, "Second");
        var inProgress = await StatusIdAsync(pm, projectId, "In progress");

        // Drop "Second" into In progress, then "First" above it.
        Assert.Equal(HttpStatusCode.NoContent, (await pm.PatchAsJsonAsync($"/api/tickets/{b}", new { statusId = inProgress, rank = 10.0 })).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, (await pm.PatchAsJsonAsync($"/api/tickets/{a}", new { statusId = inProgress, rank = 5.0 })).StatusCode);

        var rows = await pm.GetFromJsonAsync<JsonElement[]>($"/api/projects/{projectId}/tickets");
        var column = rows!.Where(r => r.GetProperty("statusId").GetGuid() == inProgress).OrderBy(r => r.GetProperty("rank").GetDouble())
            .Select(r => r.GetProperty("title").GetString());
        Assert.Equal(["First", "Second"], column);
    }

    [Fact]
    public async Task Viewer_cannot_move()
    {
        var owner = await app.SignUpAsync("Vi Owner", "vi@move.dev", "View Move Co");
        var projectId = await TestApp.CreateProjectAsync(owner, "Look only", "LO");
        var id = await CreateAsync(owner, projectId, "Stay put");
        var viewer = await app.InviteAndJoinAsync(owner, "Vera Viewer", "vera@move.dev", OrgRole.Member);
        await owner.PostAsJsonAsync($"/api/projects/{projectId}/members", new { email = "vera@move.dev", role = "Viewer" });
        var done = await StatusIdAsync(owner, projectId, "Done");

        var move = await viewer.PatchAsJsonAsync($"/api/tickets/{id}", new { statusId = done, rank = 1.0 });

        Assert.Equal(HttpStatusCode.Forbidden, move.StatusCode);
        var row = (await owner.GetFromJsonAsync<JsonElement[]>($"/api/projects/{projectId}/tickets"))!.Single();
        Assert.NotEqual(done, row.GetProperty("statusId").GetGuid());
    }

    private static async Task<Guid> CreateAsync(HttpClient client, Guid projectId, string title)
    {
        var res = await client.PostAsJsonAsync($"/api/projects/{projectId}/tickets", new { type = "Task", title });
        return (await res.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("id").GetGuid();
    }

    private static async Task<Guid> StatusIdAsync(HttpClient client, Guid projectId, string name) =>
        (await client.GetFromJsonAsync<JsonElement>($"/api/projects/{projectId}")).GetProperty("statuses").EnumerateArray()
        .First(s => s.GetProperty("name").GetString() == name).GetProperty("id").GetGuid();
}
