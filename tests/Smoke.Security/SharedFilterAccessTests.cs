using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Platform;
using TestSupport;

namespace Smoke.Security;

/// <summary>Shared filters: only the owner's audience opens the link, and nobody ever sees a ticket of a project they can't open.</summary>
public sealed class SharedFilterAccessTests(TestApp app) : IClassFixture<TestApp>
{
    [Fact]
    public async Task Someone_not_on_the_share_list_another_org_and_a_signed_out_visitor_get_nothing()
    {
        var pm = await app.SignUpAsync("Pia Owner", "pia@sf1.dev", "Filters A");
        var web = await TestApp.CreateProjectAsync(pm, "Website", "WEB"); // everyone in the org can open it
        await TicketAsync(pm, web, "Listed ticket");
        var ann = await app.InviteAndJoinAsync(pm, "Ann Listed", "ann@sf1.dev", OrgRole.Member);
        var bob = await app.InviteAndJoinAsync(pm, "Bob Outside", "bob@sf1.dev", OrgRole.Member);
        var other = await app.SignUpAsync("Olga Other", "olga@sf1b.dev", "Filters B");
        var id = await SaveAsync(pm, web, new { name = "Launch list", kind = "filter", query = "sprint=all", shared = false, people = new[] { await IdAsync(ann) } });

        var seen = await ann.GetFromJsonAsync<JsonElement>($"/api/views/{id}/tickets");
        Assert.Equal(1, seen.GetProperty("total").GetInt32());
        Assert.Equal(JsonValueKind.Null, seen.GetProperty("view").GetProperty("people").ValueKind); // only the owner sees the share list
        Assert.Contains("Launch list", await ann.GetStringAsync("/api/views"));
        Assert.Contains("Launch list", await ann.GetStringAsync($"/api/projects/{web}/views"));

        foreach (var stranger in new[] { bob, other })
        {
            var res = await stranger.GetAsync($"/api/views/{id}/tickets");
            Assert.Equal(HttpStatusCode.NotFound, res.StatusCode);
            var body = await res.Content.ReadAsStringAsync();
            Assert.DoesNotContain("Launch list", body);
            Assert.DoesNotContain("Listed ticket", body);
            Assert.DoesNotContain("Launch list", await stranger.GetStringAsync("/api/views"));
            Assert.Equal(HttpStatusCode.NotFound, (await stranger.PutAsJsonAsync($"/api/views/{id}", new { name = "Mine now", kind = "filter", query = "", projectIds = new[] { web } })).StatusCode);
            Assert.Equal(HttpStatusCode.NotFound, (await stranger.DeleteAsync($"/api/views/{id}")).StatusCode);
        }

        Assert.DoesNotContain("Launch list", await bob.GetStringAsync($"/api/projects/{web}/views"));
        Assert.Equal(HttpStatusCode.Unauthorized, (await app.Client().GetAsync($"/api/views/{id}/tickets")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await ann.PutAsJsonAsync($"/api/views/{id}", new { name = "Mine now", kind = "filter", query = "", projectIds = new[] { web } })).StatusCode);

        // Another org's project in the query, the options or a save: as if it did not exist.
        Assert.Equal(0, (await other.GetFromJsonAsync<JsonElement>($"/api/views/preview?project={web}&sprint=all")).GetProperty("total").GetInt32());
        Assert.DoesNotContain("Website", await other.GetStringAsync($"/api/views/options?project={web}"));
        Assert.Equal("[]", await other.GetStringAsync($"/api/views/people?project={web}"));
        var own = await TestApp.CreateProjectAsync(other, "Own", "OWN");
        Assert.Equal(HttpStatusCode.BadRequest, (await other.PostAsJsonAsync($"/api/projects/{own}/views", new { name = "Reach", kind = "filter", query = "", projectIds = new[] { web } })).StatusCode);

        // Taken off the list: the link stops working at once.
        Assert.Equal(HttpStatusCode.NoContent, (await pm.PutAsJsonAsync($"/api/views/{id}", new { name = "Launch list", kind = "filter", query = "sprint=all", projectIds = new[] { web } })).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await ann.GetAsync($"/api/views/{id}/tickets")).StatusCode);
    }

    [Fact]
    public async Task A_viewer_with_access_to_some_projects_sees_only_their_tickets_and_no_trace_of_the_others()
    {
        var pm = await app.SignUpAsync("Pat Owner", "pat@sf2.dev", "Filters C");
        var open = await TestApp.CreateProjectAsync(pm, "Open work", "OPN", visibility: "Members");
        var secret = await TestApp.CreateProjectAsync(pm, "Secret merger", "SEC", visibility: "Members");
        await TicketAsync(pm, open, "Seen ticket");
        await TicketAsync(pm, secret, "Hidden ticket", "merger-label");
        var guest = await app.InviteAndJoinAsync(pm, "Gil Guest", "gil@sf2.dev", OrgRole.Guest);
        await pm.PostAsJsonAsync($"/api/projects/{open}/members", new { email = "gil@sf2.dev", role = "Developer" });
        var none = await app.InviteAndJoinAsync(pm, "Ned None", "ned@sf2.dev", OrgRole.Member);
        await app.DrainOutboxAsync();

        // Shared with the projects. The project the guest can't open comes first, so the filter is not found through it.
        var id = await SaveAsync(pm, secret, new { name = "Both", kind = "filter", query = "sprint=all", shared = true, projectIds = new[] { open } });
        Assert.Equal(2, (await pm.GetFromJsonAsync<JsonElement>($"/api/views/{id}/tickets")).GetProperty("total").GetInt32());
        var body = await guest.GetStringAsync($"/api/views/{id}/tickets");
        Assert.Equal(1, JsonDocument.Parse(body).RootElement.GetProperty("total").GetInt32());
        Assert.Contains("Seen ticket", body);
        var traces = new[] { body, await guest.GetStringAsync("/api/views"), await guest.GetStringAsync($"/api/views/preview?project={open}&project={secret}&sprint=all"), await guest.GetStringAsync($"/api/views/options?project={open}&project={secret}") };
        foreach (var text in traces)
        {
            Assert.DoesNotContain("Hidden ticket", text);
            Assert.DoesNotContain("Secret merger", text);
            Assert.DoesNotContain("merger-label", text);
            Assert.DoesNotContain(secret.ToString(), text);
        }

        // No access to any of its projects: not found, and nobody can put such a person on the list.
        Assert.Equal(HttpStatusCode.NotFound, (await none.GetAsync($"/api/views/{id}/tickets")).StatusCode);
        var refused = await pm.PostAsJsonAsync($"/api/projects/{open}/views", new { name = "For Ned", kind = "filter", query = "", people = new[] { await IdAsync(none) } });
        Assert.Equal(HttpStatusCode.BadRequest, refused.StatusCode);
        Assert.DoesNotContain("Ned None", await pm.GetStringAsync($"/api/views/people?project={open}"));

        // Leaving the project closes the link, also for someone on the list.
        var named = await SaveAsync(pm, open, new { name = "For Gil", kind = "filter", query = "sprint=all", people = new[] { await IdAsync(guest) } });
        Assert.Equal(HttpStatusCode.OK, (await guest.GetAsync($"/api/views/{named}/tickets")).StatusCode);
        var seat = (await pm.GetFromJsonAsync<JsonElement[]>($"/api/projects/{open}/members"))!.Single(m => m.GetProperty("email").GetString() == "gil@sf2.dev").GetProperty("id").GetGuid();
        Assert.Equal(HttpStatusCode.NoContent, (await pm.DeleteAsync($"/api/projects/{open}/members/{seat}")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await guest.GetAsync($"/api/views/{named}/tickets")).StatusCode);
    }

    private static async Task<Guid> SaveAsync(HttpClient client, Guid projectId, object body)
    {
        var res = await client.PostAsJsonAsync($"/api/projects/{projectId}/views", body);
        Assert.True(res.IsSuccessStatusCode, await res.Content.ReadAsStringAsync());
        return (await res.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("id").GetGuid();
    }

    private static async Task<Guid> IdAsync(HttpClient client) => (await client.GetFromJsonAsync<JsonElement>("/api/auth/me")).GetProperty("userId").GetGuid();

    private static async Task TicketAsync(HttpClient client, Guid projectId, string title, params string[] labels) =>
        Assert.Equal(HttpStatusCode.Created, (await client.PostAsJsonAsync($"/api/projects/{projectId}/tickets", new { type = "Task", title, labels })).StatusCode);
}
