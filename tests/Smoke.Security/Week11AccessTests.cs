using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Platform;
using TestSupport;

namespace Smoke.Security;

/// <summary>Week 11: search never returns what the user can't open (filtered in SQL), and a view link never leaks tickets or counts.</summary>
public sealed class Week11AccessTests(TestApp app) : IClassFixture<TestApp>
{
    [Fact]
    public async Task Search_security_other_org_uninvited_guest_and_archived_project_return_nothing_and_private_todos_never_show()
    {
        var pm = await app.SignUpAsync("Sam Search", "sam@s11.dev", "Search A");
        var web = await TestApp.CreateProjectAsync(pm, "Website", "WEB");
        var app1 = await TestApp.CreateProjectAsync(pm, "Mobile", "APP");
        var old = await TestApp.CreateProjectAsync(pm, "Legacy", "OLD");
        var webTicket = await TicketAsync(pm, web, "Secret zebra launch");
        await TicketAsync(pm, app1, "Secret zebra app");
        await TicketAsync(pm, old, "Secret zebra legacy");
        Assert.Equal(HttpStatusCode.Created, (await pm.PostAsJsonAsync($"/api/tickets/{webTicket}/comments", new { body = "zebra plan in the comment" })).StatusCode);
        Assert.Equal(HttpStatusCode.Created, (await pm.PostAsJsonAsync("/api/todos", new { title = "zebra private todo" })).StatusCode);

        var guest = await app.InviteAndJoinAsync(pm, "Gus Guest", "gus@s11.dev", OrgRole.Guest);
        await pm.PostAsJsonAsync($"/api/projects/{app1}/members", new { email = "gus@s11.dev", role = "Developer" });
        var viewer = await app.InviteAndJoinAsync(pm, "Vic Viewer", "vic@s11.dev", OrgRole.Member);
        await pm.PostAsJsonAsync($"/api/projects/{old}/members", new { email = "vic@s11.dev", role = "Viewer" });
        await app.DrainOutboxAsync();
        Assert.Equal(HttpStatusCode.NoContent, (await pm.PostAsJsonAsync($"/api/projects/{old}/archive", new { confirmKey = "OLD" })).StatusCode);
        var other = await app.SignUpAsync("Bea B", "bea@s11b.dev", "Search B");

        Assert.Empty(await KeysAsync(other, "zebra"));                                 // another org: nothing
        Assert.Equal(["APP-1"], await KeysAsync(guest, "zebra"));                       // guest: only the invited project, not WEB (ticket or comment)
        Assert.DoesNotContain("OLD-1", await KeysAsync(viewer, "zebra"));               // archived, toggle off
        Assert.Contains("OLD-1", await KeysAsync(viewer, "zebra", archived: true));     // the toggle shows it
        Assert.Empty(await KeysAsync(guest, "WEB-1"));                                  // exact key of a project they can't open

        var mine = await HitsAsync(pm, "zebra");
        Assert.DoesNotContain(mine, h => h.GetProperty("title").GetString()!.Contains("private todo")); // private to-dos are never searched
        Assert.Contains(mine, h => h.GetProperty("kind").GetString() == "comment");
    }

    [Fact]
    public async Task Saved_view_link_of_a_project_the_developer_cannot_open_shows_no_tickets_no_counts_and_no_500()
    {
        var pm = await app.SignUpAsync("Pia Views", "pia@v11.dev", "Views A");
        var abc = await TestApp.CreateProjectAsync(pm, "Alpha", "ABC", visibility: "Members");
        await TicketAsync(pm, abc, "Hidden work");
        var saved = await pm.PostAsJsonAsync($"/api/projects/{abc}/views", new { name = "All open", kind = "table", query = "sprint=all", shared = true });
        Assert.Equal(HttpStatusCode.OK, saved.StatusCode);
        var viewId = (await saved.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("id").GetGuid();
        Assert.Equal(1, (await pm.GetFromJsonAsync<JsonElement>($"/api/views/{viewId}/tickets")).GetProperty("total").GetInt32());

        var dev = await app.InviteAndJoinAsync(pm, "Dev Out", "dev@v11.dev", OrgRole.Member); // not a member of the private ABC
        var res = await dev.GetAsync($"/api/views/{viewId}/tickets");

        // 404 like every object the user can't open (the page shows an empty list): no tickets, no total, not even the view's name.
        Assert.Equal(HttpStatusCode.NotFound, res.StatusCode);
        var body = await res.Content.ReadAsStringAsync();
        Assert.DoesNotContain("total", body);
        Assert.DoesNotContain("Hidden work", body);
        Assert.DoesNotContain("All open", body);
        var none = await dev.GetAsync($"/api/views/{Guid.NewGuid()}/tickets");
        Assert.Equal(HttpStatusCode.NotFound, none.StatusCode); // same answer as no view at all
        Assert.Equal(JsonDocument.Parse(body).RootElement.GetProperty("title").GetString(), (await none.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("title").GetString());
        Assert.Equal(HttpStatusCode.NotFound, (await dev.GetAsync($"/api/projects/{abc}/tickets/export.csv")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await dev.GetAsync($"/api/projects/{abc}/views")).StatusCode);

        // A Viewer may keep a private view but not share one.
        var viewer = await app.InviteAndJoinAsync(pm, "Vee Viewer", "vee@v11.dev", OrgRole.Member);
        await pm.PostAsJsonAsync($"/api/projects/{abc}/members", new { email = "vee@v11.dev", role = "Viewer" });
        await app.DrainOutboxAsync();
        Assert.Equal(HttpStatusCode.Forbidden, (await viewer.PostAsJsonAsync($"/api/projects/{abc}/views", new { name = "Mine", kind = "board", query = "", shared = true })).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await viewer.PostAsJsonAsync($"/api/projects/{abc}/views", new { name = "Mine", kind = "board", query = "", shared = false })).StatusCode);
    }

    private static async Task<List<JsonElement>> HitsAsync(HttpClient client, string q, bool archived = false)
    {
        var res = await client.GetFromJsonAsync<JsonElement>($"/api/search?q={Uri.EscapeDataString(q)}&limit=50&archived={archived.ToString().ToLowerInvariant()}");
        return [.. res.GetProperty("groups").EnumerateArray().SelectMany(g => g.GetProperty("hits").EnumerateArray())];
    }

    private static async Task<List<string>> KeysAsync(HttpClient client, string q, bool archived = false) =>
        [.. (await HitsAsync(client, q, archived)).Where(h => h.GetProperty("kind").GetString() is "ticket" or "comment")
            .Select(h => h.GetProperty("ref").GetString()!).Distinct().Order()];

    private static async Task<Guid> TicketAsync(HttpClient client, Guid projectId, string title)
    {
        var res = await client.PostAsJsonAsync($"/api/projects/{projectId}/tickets", new { type = "Task", title });
        Assert.Equal(HttpStatusCode.Created, res.StatusCode);
        return (await res.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("id").GetGuid();
    }
}
