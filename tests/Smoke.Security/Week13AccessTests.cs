using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Platform;
using TestSupport;

namespace Smoke.Security;

/// <summary>Week 13: feeds and insights never show a project the reader can't open.</summary>
public sealed class Week13AccessTests(TestApp app) : IClassFixture<TestApp>
{
    [Fact]
    public async Task Events_of_a_project_the_user_cannot_open_never_reach_a_feed_or_an_insight()
    {
        var owner = await app.SignUpAsync("Wes Web", "wes@s13.dev", "Feeds");
        var uma = await app.InviteAndJoinAsync(owner, "Uma Outside", "uma@s13.dev", OrgRole.Member);
        var ownerId = (await owner.GetFromJsonAsync<JsonElement>("/api/auth/me")).GetProperty("userId").GetGuid();
        var web = await TestApp.CreateProjectAsync(owner, "Website", "WEB", "Members");
        var open = await TestApp.CreateProjectAsync(owner, "Open work", "OPN");
        await owner.PostAsJsonAsync($"/api/projects/{open}/members", new { email = "uma@s13.dev", role = "Viewer" });
        var secret = await (await owner.PostAsJsonAsync($"/api/projects/{web}/tickets", new { type = "Task", title = "Secret launch" })).Content.ReadFromJsonAsync<JsonElement>();
        await owner.PostAsJsonAsync($"/api/projects/{open}/tickets", new { type = "Task", title = "Plain work" });
        await app.DrainOutboxAsync();

        Assert.Equal(HttpStatusCode.NotFound, (await uma.GetAsync($"/api/projects/{web}/feed")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await uma.GetAsync($"/api/tickets/{secret.GetProperty("id").GetGuid()}/times")).StatusCode);
        foreach (var url in new[]
        {
            $"/api/people/{ownerId}/feed", $"/api/projects/{open}/feed", "/api/dashboard", "/api/insights/tickets?metric=Open", "/api/insights/table?metric=Open&by=Project",
            "/api/insights/table.csv?metric=Open&by=Project", "/api/insights/flow", "/api/insights/cycle", "/api/insights/milestones",
        })
        {
            var text = await uma.GetStringAsync(url);
            Assert.False(text.Contains("WEB-") || text.Contains("Secret") || text.Contains("Website") || text.Contains(web.ToString()), $"{url}: {text}");
        }

        foreach (var url in new[] { "cycle", "flow", "table", "table.csv", "tickets", "milestones" })
        {
            Assert.Equal(HttpStatusCode.NotFound, (await uma.GetAsync($"/api/insights/{url}?projectId={web}")).StatusCode);
        }

        // An event id from the hidden project is no way in either.
        var hidden = (await owner.GetFromJsonAsync<JsonElement>($"/api/projects/{web}/feed")).GetProperty("items")[0].GetProperty("id").GetGuid();
        Assert.Equal(0, (await uma.GetFromJsonAsync<JsonElement>($"/api/people/{ownerId}/feed?before={hidden}")).GetProperty("items").GetArrayLength());

        // The same feeds do show the open project, and the owner sees both.
        Assert.Contains("OPN-1", await uma.GetStringAsync($"/api/people/{ownerId}/feed"));
        Assert.Contains("WEB-1", await owner.GetStringAsync($"/api/people/{ownerId}/feed"));
    }

    [Fact]
    public async Task Members_cannot_change_the_theme_or_setup_and_customer_orgs_cannot_open_the_funnel()
    {
        var owner = await app.SignUpAsync("Theo Owner", "theo@s13t.dev", "Theme Guard");
        var member = await app.InviteAndJoinAsync(owner, "Mia Member", "mia@s13t.dev", OrgRole.Member);
        foreach (var url in new[] { "/api/org/theme", "/api/org/setup" })
        {
            Assert.Equal(HttpStatusCode.Forbidden, (await member.GetAsync(url)).StatusCode);
        }

        Assert.Equal(HttpStatusCode.Forbidden, (await member.PutAsJsonAsync("/api/org/theme", new { preset = "plum" })).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await member.PostAsync("/api/org/setup/close", null)).StatusCode);
        foreach (var client in new[] { owner, member, app.CreateClient() })
        {
            Assert.Equal(HttpStatusCode.NotFound, (await client.GetAsync("/api/admin/activation")).StatusCode);
        }
    }

    [Fact]
    public async Task External_sign_in_does_not_exist_while_it_is_switched_off()
    {
        var client = await app.SignUpAsync("Flo Flag", "flo@s13f.dev", "Flag Co");
        foreach (var url in new[] { "", "/google/start", "/microsoft/start", "/google/callback", "/microsoft/callback", "/done", "/pending" })
        {
            Assert.Equal(HttpStatusCode.NotFound, (await client.GetAsync("/api/auth/external" + url)).StatusCode);
        }

        Assert.Equal(HttpStatusCode.NotFound, (await client.PostAsJsonAsync("/api/auth/external/signup", new { name = "x", orgName = "x", acceptTerms = true })).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await client.PostAsync("/api/auth/external/link", null)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await client.GetAsync("/api/me/external-logins")).StatusCode);
        Assert.Equal("{\"providers\":[]}", await client.GetStringAsync("/api/public/sign-in-options"));
    }
}
