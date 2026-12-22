using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using TestSupport;
using Tickets.Application;

namespace Modules.Tickets.Tests;

/// <summary>
/// Week 10 required smoke tests (FR-15.2–15.5). The org has projects PRJ and WEB linked to the repo; ABC is another org's project.
/// </summary>
public sealed class Week10GitTests(TestApp app) : IClassFixture<TestApp>
{
    [Fact]
    public async Task Keys_main_branch_and_PR_title_link_PRJ_12_and_WEB_3()
    {
        var s = await SetUpAsync("g10a", 1001, "5001");

        await GitHubKit.SendAsync(app, "push", GitHubKit.Push(1001, "5001", "feature/PRJ-12-login", "aaa1111", "wip", created: true));
        await GitHubKit.SendAsync(app, "pull_request", GitHubKit.Pr(1001, "5001", 7, "PRJ-12, WEB-3: fix auth", "feature/PRJ-12-login"));

        var prj12 = await GitHubKit.DevelopmentAsync(s.Pm, s.Prj12);
        Assert.Equal("feature/PRJ-12-login", prj12.GetProperty("branches")[0].GetProperty("name").GetString());
        Assert.Equal(7, prj12.GetProperty("pullRequests")[0].GetProperty("number").GetInt32());
        Assert.Equal(7, (await GitHubKit.DevelopmentAsync(s.Pm, s.Web3)).GetProperty("pullRequests")[0].GetProperty("number").GetInt32());
    }

    [Fact]
    public async Task Keys_edge_only_this_orgs_existing_whole_word_keys_link()
    {
        // Pure matcher: case-insensitive, whole word, only keys of projects linked to the repo.
        Assert.Equal([("PRJ", 999), ("PRJ", 12)], GitKeys.Find(new HashSet<string> { "PRJ", "WEB" }, "fixes ABC-5 and PRJ-999 and prj-12 and XPRJ-12"));

        var s = await SetUpAsync("g10b", 1002, "5002");
        var other = await app.SignUpAsync("Other Pm", "pm@g10b-other.dev", "Other g10b");
        var abc = await TestApp.CreateProjectAsync(other, "Other", "ABC");
        for (var i = 0; i < 5; i++)
        {
            await TicketAsync(other, abc, $"ABC {i}");
        }

        var abc5 = (await other.GetFromJsonAsync<JsonElement>("/api/tickets/ABC-5")).GetProperty("id").GetGuid();

        await GitHubKit.SendAsync(app, "push", GitHubKit.Push(1002, "5002", "main", "bbb2222", "fixes ABC-5 and PRJ-999 and prj-12 and XPRJ-12"));

        var commits = (await GitHubKit.DevelopmentAsync(s.Pm, s.Prj12)).GetProperty("commits");
        Assert.Equal(1, commits.GetArrayLength()); // prj-12 linked once (XPRJ-12 is not a key)
        Assert.Equal("bbb2222", commits[0].GetProperty("sha").GetString());
        Assert.Equal(0, (await GitHubKit.DevelopmentAsync(other, abc5)).GetProperty("commits").GetArrayLength()); // other org: ignored
        Assert.Equal(HttpStatusCode.NotFound, (await s.Pm.GetAsync("/api/tickets/PRJ-999")).StatusCode); // no such ticket, nothing made
    }

    [Fact]
    public async Task Webhook_security_bad_signature_is_401_and_a_replayed_delivery_is_not_processed_again()
    {
        var s = await SetUpAsync("g10c", 1003, "5003");

        var forged = await GitHubKit.SendAsync(app, "pull_request", GitHubKit.Pr(1003, "5003", 1, "PRJ-12 forged", "x"), secret: "wrong");
        Assert.Equal(HttpStatusCode.Unauthorized, forged.StatusCode);
        Assert.Equal(0, (await GitHubKit.DevelopmentAsync(s.Pm, s.Prj12)).GetProperty("pullRequests").GetArrayLength());

        var id = Guid.NewGuid().ToString();
        Assert.Equal(HttpStatusCode.Accepted, (await GitHubKit.SendAsync(app, "pull_request", GitHubKit.Pr(1003, "5003", 2, "PRJ-12 real", "y"), id)).StatusCode);
        var replay = await GitHubKit.SendAsync(app, "pull_request", GitHubKit.Pr(1003, "5003", 3, "WEB-3 replayed", "z"), id); // same id, new body
        Assert.Equal(HttpStatusCode.Accepted, replay.StatusCode);

        Assert.Equal(1, (await GitHubKit.DevelopmentAsync(s.Pm, s.Prj12)).GetProperty("pullRequests").GetArrayLength());
        Assert.Equal(0, (await GitHubKit.DevelopmentAsync(s.Pm, s.Web3)).GetProperty("pullRequests").GetArrayLength());
    }

    [Fact]
    public async Task Automation_main_PR_opened_then_merged_moves_In_review_then_Ready_for_QA_as_GitHub()
    {
        var s = await SetUpAsync("g10d", 1004, "5004");
        await MoveAsync(s, s.Prj12, "In progress");

        await GitHubKit.SendAsync(app, "pull_request", GitHubKit.Pr(1004, "5004", 4, "PRJ-12: login", "feature/PRJ-12-login"));
        Assert.Equal("In review", await StatusAsync(s, s.Prj12));
        await GitHubKit.SendAsync(app, "pull_request", GitHubKit.Pr(1004, "5004", 4, "PRJ-12: login", "feature/PRJ-12-login", state: "closed", merged: true));
        Assert.Equal("Ready for QA", await StatusAsync(s, s.Prj12));

        var history = (await s.Pm.GetFromJsonAsync<JsonElement[]>($"/api/tickets/{s.Prj12}/activity"))!
            .Where(a => a.GetProperty("actorName").GetString() == GitSync.Actor)
            .Select(a => a.GetProperty("changes")[0].GetProperty("to").GetString()).ToList();
        Assert.Equal(["Ready for QA", "In review"], history); // newest first

        var cycle = (await GitHubKit.DevelopmentAsync(s.Pm, s.Prj12)).GetProperty("cycle"); // FR-15.5
        Assert.NotEqual(JsonValueKind.Null, cycle.GetProperty("prOpenedAt").ValueKind);
        Assert.NotEqual(JsonValueKind.Null, cycle.GetProperty("prMergedAt").ValueKind);
    }

    [Fact]
    public async Task Automation_edge_a_merged_PR_on_a_Done_ticket_leaves_it_Done()
    {
        var s = await SetUpAsync("g10e", 1005, "5005");
        await MoveAsync(s, s.Prj12, "Done");

        await GitHubKit.SendAsync(app, "pull_request", GitHubKit.Pr(1005, "5005", 5, "PRJ-12 late fix", "fix/PRJ-12", state: "closed", merged: true));

        Assert.Equal("Done", await StatusAsync(s, s.Prj12));
    }

    [Fact]
    public async Task Week11_automation_follows_the_target_status_the_PM_picked()
    {
        var s = await SetUpAsync("g11a", 1101, "5101");
        await MoveAsync(s, s.Prj12, "In progress");
        var qa = await StatusIdAsync(s, "Ready for QA");
        var git = $"/api/projects/{s.Prj}/integrations/github";
        var put = await s.Pm.PutAsJsonAsync($"{git}/automation", new { prOpened = true, prMerged = true, branchCreated = false, prOpenedStatusId = qa });
        Assert.Equal(HttpStatusCode.OK, put.StatusCode);
        Assert.Equal(qa, (await s.Pm.GetFromJsonAsync<JsonElement>(git)).GetProperty("automation").GetProperty("prOpenedStatusId").GetGuid());
        Assert.Equal(HttpStatusCode.BadRequest, (await s.Pm.PutAsJsonAsync($"{git}/automation", new { prOpened = true, prMerged = true, branchCreated = false, prOpenedStatusId = Guid.NewGuid() })).StatusCode);

        await GitHubKit.SendAsync(app, "pull_request", GitHubKit.Pr(1101, "5101", 6, "PRJ-12: login", "feature/PRJ-12"));

        Assert.Equal("Ready for QA", await StatusAsync(s, s.Prj12));
    }

    private sealed record Setup(HttpClient Pm, Guid Prj, Guid Prj12, Guid Web3);

    /// <summary>Org with PRJ (12 tickets) and WEB (3 tickets), both linked to one repo of the org's installation.</summary>
    private async Task<Setup> SetUpAsync(string tag, long installationId, string repoId)
    {
        var pm = await app.SignUpAsync("Git Pm", $"pm@{tag}.dev", $"Git {tag}");
        var prj = await TestApp.CreateProjectAsync(pm, "Product", "PRJ");
        var web = await TestApp.CreateProjectAsync(pm, "Website", "WEB");
        Guid prj12 = default, web3 = default;
        for (var i = 1; i <= 12; i++)
        {
            prj12 = await TicketAsync(pm, prj, $"Story {i}");
        }

        for (var i = 1; i <= 3; i++)
        {
            web3 = await TicketAsync(pm, web, $"Page {i}");
        }

        await app.DrainOutboxAsync(); // new projects get the PR rules on
        await GitHubKit.SeedRepoAsync(app, installationId, repoId, prj, web);
        return new Setup(pm, prj, prj12, web3);
    }

    private static async Task<Guid> TicketAsync(HttpClient client, Guid projectId, string title)
    {
        var res = await client.PostAsJsonAsync($"/api/projects/{projectId}/tickets", new { type = "Task", title });
        Assert.Equal(HttpStatusCode.Created, res.StatusCode);
        return (await res.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("id").GetGuid();
    }

    private static async Task MoveAsync(Setup s, Guid ticketId, string status) =>
        Assert.Equal(HttpStatusCode.NoContent, (await s.Pm.PatchAsJsonAsync($"/api/tickets/{ticketId}", new { statusId = await StatusIdAsync(s, status) })).StatusCode);

    private static async Task<string> StatusAsync(Setup s, Guid ticketId)
    {
        var statusId = (await s.Pm.GetFromJsonAsync<JsonElement[]>($"/api/projects/{s.Prj}/tickets"))!.Single(t => t.GetProperty("id").GetGuid() == ticketId).GetProperty("statusId").GetGuid();
        return (await s.Pm.GetFromJsonAsync<JsonElement>($"/api/projects/{s.Prj}")).GetProperty("statuses").EnumerateArray()
            .Single(x => x.GetProperty("id").GetGuid() == statusId).GetProperty("name").GetString()!;
    }

    private static async Task<Guid> StatusIdAsync(Setup s, string name) =>
        (await s.Pm.GetFromJsonAsync<JsonElement>($"/api/projects/{s.Prj}")).GetProperty("statuses").EnumerateArray()
        .First(x => x.GetProperty("name").GetString() == name).GetProperty("id").GetGuid();
}
