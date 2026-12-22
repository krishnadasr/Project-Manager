using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Platform;
using TestSupport;

namespace Smoke.Security;

/// <summary>Week 10: who may connect Git (server-checked), Git data per org, and webhooks never linking across orgs.</summary>
public sealed class Week10AccessTests(TestApp app) : IClassFixture<TestApp>
{
    [Fact]
    public async Task A_Developer_cannot_connect_a_repo_or_change_the_rules()
    {
        var pm = await app.SignUpAsync("Pat Pm", "pat@git-acl.dev", "Git ACL");
        var projectId = await TestApp.CreateProjectAsync(pm, "Acl", "ACL");
        var dev = await app.InviteAndJoinAsync(pm, "dev", "dev@git-acl.dev", OrgRole.Member);
        await pm.PostAsJsonAsync($"/api/projects/{projectId}/members", new { email = "dev@git-acl.dev", role = "Developer" });
        var git = $"/api/projects/{projectId}/integrations/github";

        Assert.Equal(HttpStatusCode.OK, (await dev.GetAsync(git)).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await dev.PostAsync($"{git}/connect", null)).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await dev.PostAsJsonAsync($"{git}/repos", new { installationId = 1, externalId = "1" })).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await dev.PutAsJsonAsync($"{git}/automation", new { prOpened = false, prMerged = false, branchCreated = true })).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await dev.DeleteAsync($"{git}/repos/{Guid.NewGuid()}")).StatusCode);
    }

    [Fact]
    public async Task Org_B_cannot_see_org_A_Git_data_and_webhooks_never_link_across_orgs()
    {
        var a = await app.SignUpAsync("Ann A", "ann@git-a.dev", "Git A");
        var aProject = await TestApp.CreateProjectAsync(a, "A", "AAA");
        var aTicket = await TicketAsync(a, aProject);
        var b = await app.SignUpAsync("Ben B", "ben@git-b.dev", "Git B");
        var bProject = await TestApp.CreateProjectAsync(b, "B", "BBB");
        var bTicket = await TicketAsync(b, bProject);
        await GitHubKit.SeedRepoAsync(app, 2001, "6001", aProject); // org A's repo

        // A's repo mentions both keys: only A's ticket links.
        await GitHubKit.SendAsync(app, "pull_request", GitHubKit.Pr(2001, "6001", 1, "AAA-1 and BBB-1: secret work", "feature/AAA-1"));

        Assert.Equal(1, (await GitHubKit.DevelopmentAsync(a, aTicket)).GetProperty("pullRequests").GetArrayLength());
        Assert.Equal(0, (await GitHubKit.DevelopmentAsync(b, bTicket)).GetProperty("pullRequests").GetArrayLength());
        Assert.Equal(HttpStatusCode.NotFound, (await b.GetAsync($"/api/tickets/{aTicket}/development")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await b.GetAsync($"/api/projects/{aProject}/integrations/github")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await b.GetAsync($"/api/projects/{aProject}/git/indicators")).StatusCode);
        var bStatus = await (await b.GetAsync($"/api/projects/{bProject}/integrations/github")).Content.ReadAsStringAsync();
        Assert.DoesNotContain("6001", bStatus); // A's repo and installation don't show in B
        Assert.DoesNotContain("2001", bStatus);
        Assert.Equal(HttpStatusCode.NotFound, (await b.PostAsJsonAsync($"/api/projects/{bProject}/integrations/github/repos", new { installationId = 2001, externalId = "6001" })).StatusCode);
    }

    private static async Task<Guid> TicketAsync(HttpClient client, Guid projectId)
    {
        var res = await client.PostAsJsonAsync($"/api/projects/{projectId}/tickets", new { type = "Task", title = "Work" });
        Assert.Equal(HttpStatusCode.Created, res.StatusCode);
        return (await res.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("id").GetGuid();
    }
}
