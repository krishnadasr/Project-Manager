using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Platform;
using TestSupport;

namespace Modules.Tickets.Tests;

/// <summary>Milestone 2: the deferred Week 1–2 ticket, QA, blocker and comment rules from TEST-PLAN.md.</summary>
public sealed class TicketRulesBacklogTests(TestApp app) : IClassFixture<TestApp>
{
    [Fact]
    public async Task Assignee_must_be_a_member_and_a_Developer_assigns_only_self()
    {
        var (pm, projectId) = await ProjectAsync("asg");
        var dev = await JoinAsync(pm, projectId, "asg", "dev", "Developer");
        var devId = await UserIdAsync(dev);
        var pmId = await UserIdAsync(pm);
        var outsider = await app.InviteAndJoinAsync(pm, "Out Sider", "out@asg.tr.dev", OrgRole.Member);

        Assert.Equal(HttpStatusCode.BadRequest, (await Create(pm, projectId, new { type = "Task", title = "x", assigneeUserId = await UserIdAsync(outsider) })).StatusCode);
        var ticket = await IdAsync(await Create(pm, projectId, new { type = "Task", title = "x" }));
        Assert.Equal(HttpStatusCode.Forbidden, (await dev.PatchAsJsonAsync($"/api/tickets/{ticket}", new { assigneeUserId = pmId })).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, (await dev.PatchAsJsonAsync($"/api/tickets/{ticket}", new { assigneeUserId = devId })).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, (await dev.PatchAsJsonAsync($"/api/tickets/{ticket}", new { assigneeUserId = (Guid?)null })).StatusCode);
    }

    [Fact]
    public async Task Sub_task_parent_must_be_in_the_same_project_and_not_a_sub_task()
    {
        var (pm, projectId) = await ProjectAsync("sub");
        var other = await TestApp.CreateProjectAsync(pm, "Other", "SBO");
        var story = await IdAsync(await Create(pm, projectId, new { type = "Story", title = "Parent" }));
        var foreign = await IdAsync(await Create(pm, other, new { type = "Story", title = "Elsewhere" }));
        var sub = await IdAsync(await Create(pm, projectId, new { type = "SubTask", title = "Child", parentId = story }));

        Assert.Equal(HttpStatusCode.BadRequest, (await Create(pm, projectId, new { type = "SubTask", title = "Bad", parentId = foreign })).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await Create(pm, projectId, new { type = "SubTask", title = "Bad", parentId = sub })).StatusCode);
    }

    [Fact]
    public async Task Bug_fields_are_saved_only_on_bugs()
    {
        var (pm, projectId) = await ProjectAsync("bug");
        await Create(pm, projectId, new { type = "Task", title = "Task", steps = "1. click", severity = "Critical" });
        await Create(pm, projectId, new { type = "Bug", title = "Bug", steps = "1. click", severity = "Critical" });

        var task = await pm.GetFromJsonAsync<JsonElement>("/api/tickets/BUG-1");
        var bug = await pm.GetFromJsonAsync<JsonElement>("/api/tickets/BUG-2");
        Assert.Equal(JsonValueKind.Null, task.GetProperty("steps").ValueKind);
        Assert.Equal(JsonValueKind.Null, task.GetProperty("severity").ValueKind);
        Assert.Equal("1. click", bug.GetProperty("steps").GetString());
        Assert.Equal("Critical", bug.GetProperty("severity").GetString());
    }

    [Fact]
    public async Task Old_project_key_still_opens_the_ticket()
    {
        var (pm, projectId) = await ProjectAsync("old");
        await Create(pm, projectId, new { type = "Task", title = "Keep me" });
        await pm.PutAsJsonAsync($"/api/projects/{projectId}", new { name = "Renamed", key = "NEW", sprintLengthWeeks = 2, estimates = "PointsOnly", visibility = "Org" });

        var res = await pm.GetFromJsonAsync<JsonElement>("/api/tickets/OLD-1");

        Assert.Equal("NEW-1", res.GetProperty("key").GetString());
    }

    [Fact]
    public async Task QA_fail_needs_a_note_only_Ready_for_QA_tickets_and_Developer_gets_403()
    {
        var (pm, projectId) = await ProjectAsync("qa");
        var dev = await JoinAsync(pm, projectId, "qa", "dev", "Developer");
        var ticket = await IdAsync(await Create(pm, projectId, new { type = "Task", title = "Check" }));

        Assert.Equal(HttpStatusCode.Conflict, (await pm.PostAsJsonAsync($"/api/tickets/{ticket}/qa", new { result = "Pass" })).StatusCode);
        var ready = (await pm.GetFromJsonAsync<JsonElement>($"/api/projects/{projectId}")).GetProperty("statuses").EnumerateArray()
            .Single(s => s.GetProperty("name").GetString() == "Ready for QA").GetProperty("id").GetGuid();
        await pm.PatchAsJsonAsync($"/api/tickets/{ticket}", new { statusId = ready });

        Assert.Equal(HttpStatusCode.BadRequest, (await pm.PostAsJsonAsync($"/api/tickets/{ticket}/qa", new { result = "Fail" })).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await dev.PostAsJsonAsync($"/api/tickets/{ticket}/qa", new { result = "Pass" })).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, (await pm.PostAsJsonAsync($"/api/tickets/{ticket}/qa", new { result = "Fail", note = "Crashes on save" })).StatusCode);
        var after = await pm.GetFromJsonAsync<JsonElement>("/api/tickets/QA-1");
        Assert.Equal("In progress", after.GetProperty("statuses").EnumerateArray().Single(s => s.GetProperty("id").GetGuid() == after.GetProperty("statusId").GetGuid()).GetProperty("name").GetString());
    }

    [Fact]
    public async Task Blocked_by_an_unknown_key_or_itself_is_400()
    {
        var (pm, projectId) = await ProjectAsync("blk");
        var ticket = await IdAsync(await Create(pm, projectId, new { type = "Task", title = "Me" }));

        Assert.Equal(HttpStatusCode.BadRequest, (await pm.PatchAsJsonAsync($"/api/tickets/{ticket}", new { blockedReason = "x", blockedByKey = "BLK-99" })).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await pm.PatchAsJsonAsync($"/api/tickets/{ticket}", new { blockedReason = "x", blockedByKey = "BLK-1" })).StatusCode);
    }

    [Fact]
    public async Task Comments_refuse_blank_over_5000_and_archived_projects_and_edits_never_renotify()
    {
        var (pm, projectId) = await ProjectAsync("cmt");
        var dev = await JoinAsync(pm, projectId, "cmt", "dev", "Developer");
        var devId = await UserIdAsync(dev);
        var ticket = await IdAsync(await Create(pm, projectId, new { type = "Task", title = "Talk" }));

        Assert.Equal(HttpStatusCode.BadRequest, (await pm.PostAsJsonAsync($"/api/tickets/{ticket}/comments", new { body = "   " })).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await pm.PostAsJsonAsync($"/api/tickets/{ticket}/comments", new { body = new string('a', 5001) })).StatusCode);
        var comment = await (await pm.PostAsJsonAsync($"/api/tickets/{ticket}/comments", new { body = "Hi @Dev", mentions = new[] { devId } })).Content.ReadFromJsonAsync<JsonElement>();
        await app.DrainOutboxAsync();
        var mails = app.Emails.To("dev@cmt.tr.dev").Count;
        await pm.PatchAsJsonAsync($"/api/comments/{comment.GetProperty("id")}", new { body = "Hi again @Dev", mentions = new[] { devId } });
        await app.DrainOutboxAsync();
        Assert.Equal(mails, app.Emails.To("dev@cmt.tr.dev").Count);

        await pm.PostAsJsonAsync($"/api/projects/{projectId}/archive", new { confirmKey = "CMT" });
        Assert.Equal(HttpStatusCode.Forbidden, (await pm.PostAsJsonAsync($"/api/tickets/{ticket}/comments", new { body = "Late" })).StatusCode);
    }

    [Fact]
    public async Task Marking_another_user_notification_read_changes_nothing()
    {
        var (pm, projectId) = await ProjectAsync("ntf");
        var dev = await JoinAsync(pm, projectId, "ntf", "dev", "Developer");
        var ticket = await IdAsync(await Create(pm, projectId, new { type = "Task", title = "Ping" }));
        await pm.PostAsJsonAsync($"/api/tickets/{ticket}/comments", new { body = "Hi", mentions = new[] { await UserIdAsync(dev) } });
        await app.DrainOutboxAsync();
        var note = (await dev.GetFromJsonAsync<JsonElement[]>("/api/notifications"))![0];

        await pm.PostAsync($"/api/notifications/{note.GetProperty("id")}/read", null);

        Assert.Equal(1, (await dev.GetFromJsonAsync<JsonElement>("/api/notifications/unread-count")).GetProperty("count").GetInt32());
    }

    [Fact]
    public async Task Project_key_validation_and_last_Project_Manager_cannot_be_removed()
    {
        var (pm, projectId) = await ProjectAsync("key");
        foreach (var key in new[] { "A", "TOOLONGKEY1", "A-B", "1AB" })
        {
            var res = await pm.PostAsJsonAsync("/api/projects", new { template = "Blank", name = "K", key, sprintLengthWeeks = 2, estimates = "PointsOnly", visibility = "Org" });
            Assert.True(res.StatusCode == HttpStatusCode.BadRequest, key);
        }

        Assert.Equal(HttpStatusCode.Created, (await pm.PostAsJsonAsync("/api/projects", new { template = "Blank", name = "K", key = "low", sprintLengthWeeks = 2, estimates = "PointsOnly", visibility = "Org" })).StatusCode);
        var me = (await pm.GetFromJsonAsync<JsonElement[]>($"/api/projects/{projectId}/members"))!.Single(m => m.GetProperty("role").GetString() == "ProjectManager");
        Assert.Equal(HttpStatusCode.Conflict, (await pm.DeleteAsync($"/api/projects/{projectId}/members/{me.GetProperty("id")}")).StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, (await pm.PatchAsJsonAsync($"/api/projects/{projectId}/members/{me.GetProperty("id")}", new { role = "Developer" })).StatusCode);
    }

    [Fact]
    public async Task Concurrent_creates_with_the_same_key_give_exactly_one_project()
    {
        var pm = await app.SignUpAsync("Con Cur", "con@race.tr.dev", "Race Keys");
        var body = new { template = "Blank", name = "Race", key = "RACE", sprintLengthWeeks = 2, estimates = "PointsOnly", visibility = "Org" };

        var codes = await Task.WhenAll(Enumerable.Range(0, 5).Select(_ => pm.PostAsJsonAsync("/api/projects", body)));

        Assert.Single(codes, r => r.StatusCode == HttpStatusCode.Created);
        Assert.All(codes.Where(r => r.StatusCode != HttpStatusCode.Created), r => Assert.Equal(HttpStatusCode.Conflict, r.StatusCode));
    }

    [Fact]
    public async Task Private_project_is_hidden_from_non_member_Members()
    {
        var (pm, _) = await ProjectAsync("prv");
        var hidden = await TestApp.CreateProjectAsync(pm, "Secret", "SEC", visibility: "Members");
        var mem = await app.InviteAndJoinAsync(pm, "Mem Ber", "mem@prv.tr.dev", OrgRole.Member);

        Assert.Equal(HttpStatusCode.NotFound, (await mem.GetAsync($"/api/projects/{hidden}")).StatusCode);
        Assert.DoesNotContain(hidden.ToString(), await mem.GetStringAsync("/api/projects"));
    }

    [Fact]
    public async Task Workflow_refuses_duplicate_names_and_WIP_outside_1_to_999()
    {
        var (pm, projectId) = await ProjectAsync("wf");
        var statuses = (await pm.GetFromJsonAsync<JsonElement>($"/api/projects/{projectId}")).GetProperty("statuses").EnumerateArray()
            .Select(s => new { id = s.GetProperty("id").GetGuid(), name = s.GetProperty("name").GetString()!, category = s.GetProperty("category").GetString()!, wipLimit = (int?)null }).ToList();

        var dup = statuses.Select((s, i) => i == 1 ? s with { name = statuses[0].name } : s).ToArray();
        var wip0 = statuses.Select((s, i) => i == 1 ? s with { wipLimit = (int?)0 } : s).ToArray();
        var wip1000 = statuses.Select((s, i) => i == 1 ? s with { wipLimit = (int?)1000 } : s).ToArray();
        var ok = statuses.Select((s, i) => i == 1 ? s with { wipLimit = (int?)999 } : s).ToArray();

        Assert.Equal(HttpStatusCode.BadRequest, (await pm.PutAsJsonAsync($"/api/projects/{projectId}/workflow", new { statuses = dup })).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await pm.PutAsJsonAsync($"/api/projects/{projectId}/workflow", new { statuses = wip0 })).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await pm.PutAsJsonAsync($"/api/projects/{projectId}/workflow", new { statuses = wip1000 })).StatusCode);
        Assert.True((await pm.PutAsJsonAsync($"/api/projects/{projectId}/workflow", new { statuses = ok })).IsSuccessStatusCode);
    }

    private async Task<(HttpClient Pm, Guid ProjectId)> ProjectAsync(string tag)
    {
        var pm = await app.SignUpAsync("Pat Rules", $"pat@{tag}.tr.dev", $"Rules {tag}");
        return (pm, await TestApp.CreateProjectAsync(pm, "Ruled", tag.ToUpperInvariant()));
    }

    private async Task<HttpClient> JoinAsync(HttpClient pm, Guid projectId, string tag, string who, string role)
    {
        var client = await app.InviteAndJoinAsync(pm, char.ToUpperInvariant(who[0]) + who[1..], $"{who}@{tag}.tr.dev", OrgRole.Member);
        await pm.PostAsJsonAsync($"/api/projects/{projectId}/members", new { email = $"{who}@{tag}.tr.dev", role });
        return client;
    }

    private static Task<HttpResponseMessage> Create(HttpClient client, Guid projectId, object body) =>
        client.PostAsJsonAsync($"/api/projects/{projectId}/tickets", body);

    private static async Task<Guid> IdAsync(HttpResponseMessage res)
    {
        Assert.Equal(HttpStatusCode.Created, res.StatusCode);
        return (await res.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("id").GetGuid();
    }

    private static async Task<Guid> UserIdAsync(HttpClient client) =>
        (await client.GetFromJsonAsync<JsonElement>("/api/auth/me")).GetProperty("userId").GetGuid();
}
