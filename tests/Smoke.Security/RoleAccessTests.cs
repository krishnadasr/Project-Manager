using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Platform;
using TestSupport;

namespace Smoke.Security;

/// <summary>Roles and isolation through the real API (cookies, filters, query filters).</summary>
public sealed class RoleAccessTests(TestApp app) : IClassFixture<TestApp>
{
    [Fact]
    public async Task User_in_org_A_gets_404_on_an_org_B_project()
    {
        var a = await app.SignUpAsync("Ann A", "ann@a.dev", "Org A");
        var b = await app.SignUpAsync("Bob B", "bob@b.dev", "Org B");
        var bProject = await TestApp.CreateProjectAsync(b, "B secret", "BS");

        Assert.Equal(HttpStatusCode.NotFound, (await a.GetAsync($"/api/projects/{bProject}")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await a.GetAsync($"/api/projects/{bProject}/members")).StatusCode);
        var list = await a.GetFromJsonAsync<JsonElement[]>("/api/projects");
        Assert.DoesNotContain(list!, p => p.GetProperty("id").GetGuid() == bProject);
    }

    [Fact]
    public async Task Org_A_cannot_read_or_post_comments_on_an_org_B_ticket()
    {
        var a = await app.SignUpAsync("Cal A", "cal@ca.dev", "Comments A");
        var b = await app.SignUpAsync("Bea B", "bea@cb.dev", "Comments B");
        var bProject = await TestApp.CreateProjectAsync(b, "B only", "BO");
        var created = await b.PostAsJsonAsync($"/api/projects/{bProject}/tickets", new { type = "Task", title = "Secret" });
        var ticketId = (await created.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("id").GetGuid();
        await b.PostAsJsonAsync($"/api/tickets/{ticketId}/comments", new { body = "B's note" });

        Assert.Equal(HttpStatusCode.NotFound, (await a.GetAsync($"/api/tickets/{ticketId}/comments")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await a.PostAsJsonAsync($"/api/tickets/{ticketId}/comments", new { body = "A was here" })).StatusCode);
        Assert.Equal(0, (await a.GetFromJsonAsync<JsonElement>("/api/notifications/unread-count")).GetProperty("count").GetInt32());
    }

    [Fact]
    public async Task Guest_sees_only_invited_projects()
    {
        var owner = await app.SignUpAsync("Gia Owner", "gia@g.dev", "Guest Org");
        var invited = await TestApp.CreateProjectAsync(owner, "Client work", "CW");
        var other = await TestApp.CreateProjectAsync(owner, "Internal", "INT"); // org-visible, still not for guests
        var guest = await app.InviteAndJoinAsync(owner, "Gus Guest", "gus@client.dev", OrgRole.Guest);
        var add = await owner.PostAsJsonAsync($"/api/projects/{invited}/members", new { email = "gus@client.dev", role = "Viewer" });
        Assert.Equal(HttpStatusCode.NoContent, add.StatusCode);

        var list = await guest.GetFromJsonAsync<JsonElement[]>("/api/projects");
        Assert.Equal([invited], list!.Select(p => p.GetProperty("id").GetGuid()));
        Assert.Equal(HttpStatusCode.NotFound, (await guest.GetAsync($"/api/projects/{other}")).StatusCode);

        // People: a guest reads their own profile (the Profile page), nobody else's; signed out gets nothing.
        async Task<Guid> Id(HttpClient c) => (await c.GetFromJsonAsync<JsonElement>("/api/auth/me")).GetProperty("userId").GetGuid();
        var (guestId, ownerId) = (await Id(guest), await Id(owner));
        Assert.Equal(HttpStatusCode.OK, (await guest.GetAsync($"/api/people/{guestId}")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await guest.GetAsync($"/api/people/{ownerId}")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await guest.GetAsync("/api/people")).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await app.Client().GetAsync($"/api/people/{guestId}")).StatusCode);
    }

    [Fact]
    public async Task Archived_project_is_read_only()
    {
        var owner = await app.SignUpAsync("Arc Owner", "arc@arc.dev", "Arc Org");
        var id = await TestApp.CreateProjectAsync(owner, "Old app", "OLD");
        Assert.Equal(HttpStatusCode.BadRequest, (await owner.PostAsJsonAsync($"/api/projects/{id}/archive", new { confirmKey = "NOPE" })).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, (await owner.PostAsJsonAsync($"/api/projects/{id}/archive", new { confirmKey = "old" })).StatusCode);

        var edit = await owner.PutAsJsonAsync($"/api/projects/{id}",
            new { name = "Renamed", key = "OLD", sprintLengthWeeks = 2, estimates = "PointsOnly", visibility = "Org" });
        Assert.Equal(HttpStatusCode.Forbidden, edit.StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await owner.GetAsync($"/api/projects/{id}")).StatusCode);

        // Deleting for good waits 30 days after archiving.
        Assert.Equal(HttpStatusCode.Conflict, (await owner.DeleteAsync($"/api/projects/{id}")).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, (await owner.PostAsync($"/api/projects/{id}/restore", null)).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, (await owner.PutAsJsonAsync($"/api/projects/{id}",
            new { name = "Renamed", key = "OLD", sprintLengthWeeks = 2, estimates = "PointsOnly", visibility = "Org" })).StatusCode);
    }

    [Fact]
    public async Task Viewer_cannot_edit_a_ticket()
    {
        var owner = await app.SignUpAsync("Vic Owner", "vic@v.dev", "View Org");
        var projectId = await TestApp.CreateProjectAsync(owner, "Viewable", "VW");
        var created = await owner.PostAsJsonAsync($"/api/projects/{projectId}/tickets", new { type = "Task", title = "Read me" });
        var key = (await created.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("key").GetString();
        var viewer = await app.InviteAndJoinAsync(owner, "Val Viewer", "val@v.dev", OrgRole.Member);
        await owner.PostAsJsonAsync($"/api/projects/{projectId}/members", new { email = "val@v.dev", role = "Viewer" });

        var ticket = await viewer.GetFromJsonAsync<JsonElement>($"/api/tickets/{key}");
        var id = ticket.GetProperty("id").GetGuid();
        var edit = await viewer.PatchAsJsonAsync($"/api/tickets/{id}", new { title = "Changed by viewer" });
        var create = await viewer.PostAsJsonAsync($"/api/projects/{projectId}/tickets", new { type = "Task", title = "Nope" });
        var done = ticket.GetProperty("statuses").EnumerateArray().Last().GetProperty("id").GetGuid();
        var move = await viewer.PatchAsJsonAsync($"/api/tickets/{id}", new { statusId = done, rank = 0.5 });

        Assert.Equal(HttpStatusCode.Forbidden, edit.StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, move.StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, create.StatusCode);
        Assert.Equal("Read me", (await viewer.GetFromJsonAsync<JsonElement>($"/api/tickets/{key}")).GetProperty("title").GetString());
    }
}
