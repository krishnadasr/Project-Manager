using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Platform;
using TestSupport;

namespace Modules.Comments.Tests;

public sealed class CommentsTests(TestApp app) : IClassFixture<TestApp>
{
    [Fact]
    public async Task Add_edit_and_delete_own_comment()
    {
        var pm = await app.SignUpAsync("Cora Pm", "cora@comments.dev", "Comment Co");
        var projectId = await TestApp.CreateProjectAsync(pm, "Chat", "CH");
        var ticketId = await TicketAsync(pm, projectId);

        var add = await pm.PostAsJsonAsync($"/api/tickets/{ticketId}/comments", new { body = "  First look  " });
        Assert.Equal(HttpStatusCode.Created, add.StatusCode);
        var id = (await add.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("id").GetGuid();
        Assert.Equal(HttpStatusCode.OK, (await pm.PatchAsJsonAsync($"/api/comments/{id}", new { body = "Second look" })).StatusCode);

        var list = await pm.GetFromJsonAsync<JsonElement[]>($"/api/tickets/{ticketId}/comments");
        var c = Assert.Single(list!);
        Assert.Equal("Second look", c.GetProperty("body").GetString());
        Assert.True(c.GetProperty("mine").GetBoolean());
        Assert.NotEqual(JsonValueKind.Null, c.GetProperty("editedAt").ValueKind);

        Assert.Equal(HttpStatusCode.NoContent, (await pm.DeleteAsync($"/api/comments/{id}")).StatusCode);
        var after = (await pm.GetFromJsonAsync<JsonElement[]>($"/api/tickets/{ticketId}/comments"))!.Single();
        Assert.True(after.GetProperty("deleted").GetBoolean());
        Assert.Equal("", after.GetProperty("body").GetString());
    }

    [Fact]
    public async Task Cannot_edit_someone_elses_comment_and_viewer_cannot_comment()
    {
        var owner = await app.SignUpAsync("Otto Owner", "otto@comments.dev", "Other Co");
        var projectId = await TestApp.CreateProjectAsync(owner, "Mine", "MN");
        var ticketId = await TicketAsync(owner, projectId);
        var add = await owner.PostAsJsonAsync($"/api/tickets/{ticketId}/comments", new { body = "Owner's words" });
        var id = (await add.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("id").GetGuid();
        var dev = await app.InviteAndJoinAsync(owner, "Dee Dev", "dee@comments.dev", OrgRole.Member);
        await owner.PostAsJsonAsync($"/api/projects/{projectId}/members", new { email = "dee@comments.dev", role = "Developer" });
        var viewer = await app.InviteAndJoinAsync(owner, "Vic Viewer", "vic@comments.dev", OrgRole.Member);
        await owner.PostAsJsonAsync($"/api/projects/{projectId}/members", new { email = "vic@comments.dev", role = "Viewer" });

        Assert.Equal(HttpStatusCode.Forbidden, (await dev.PatchAsJsonAsync($"/api/comments/{id}", new { body = "Hijack" })).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await dev.DeleteAsync($"/api/comments/{id}")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await viewer.PostAsJsonAsync($"/api/tickets/{ticketId}/comments", new { body = "Hi" })).StatusCode);
        Assert.Single((await viewer.GetFromJsonAsync<JsonElement[]>($"/api/tickets/{ticketId}/comments"))!); // can still read
    }

    private static async Task<Guid> TicketAsync(HttpClient client, Guid projectId)
    {
        var res = await client.PostAsJsonAsync($"/api/projects/{projectId}/tickets", new { type = "Task", title = "Talk about it" });
        return (await res.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("id").GetGuid();
    }
}
