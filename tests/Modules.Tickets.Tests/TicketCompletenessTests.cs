using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using TestSupport;
using Tickets.Infrastructure;

namespace Modules.Tickets.Tests;

/// <summary>Week 8 Task 1 (FR-4): hierarchy, links, checklists, history, watchers, clone and move.</summary>
public sealed class TicketCompletenessTests(TestApp app) : IClassFixture<TestApp>
{
    [Fact]
    public async Task Main_hierarchy_sub_task_under_epic_is_refused_story_under_epic_updates_progress()
    {
        var pm = await app.SignUpAsync("Hal Pm", "hal@tree.dev", "Tree Co");
        var projectId = await TestApp.CreateProjectAsync(pm, "Tree", "TRE");
        var epic = await CreateAsync(pm, projectId, new { type = "Epic", title = "Checkout" });

        var subUnderEpic = await pm.PostAsJsonAsync($"/api/projects/{projectId}/tickets", new { type = "SubTask", title = "Bad", parentId = epic });
        Assert.Equal(HttpStatusCode.BadRequest, subUnderEpic.StatusCode);

        var story = await CreateAsync(pm, projectId, new { type = "Story", title = "Pay by card", parentId = epic, points = 5 });
        await CreateAsync(pm, projectId, new { type = "Task", title = "Receipts", parentId = epic, points = 3 });
        var done = await StatusIdAsync(pm, projectId, "Done");
        await pm.PatchAsJsonAsync($"/api/tickets/{story}", new { statusId = done });

        var progress = (await pm.GetFromJsonAsync<JsonElement>("/api/tickets/TRE-1")).GetProperty("progress");
        Assert.Equal((1, 2, 5m, 8m), (progress.GetProperty("done").GetInt32(), progress.GetProperty("total").GetInt32(),
            progress.GetProperty("donePoints").GetDecimal(), progress.GetProperty("totalPoints").GetDecimal()));
        // Edge: an epic can't go under another ticket.
        Assert.Equal(HttpStatusCode.BadRequest, (await pm.PatchAsJsonAsync($"/api/tickets/{epic}", new { parentId = story })).StatusCode);
    }

    [Fact]
    public async Task Edge_move_gives_a_new_key_keeps_the_old_one_working_and_maps_status_by_category()
    {
        var pm = await app.SignUpAsync("Mia Pm", "mia@move.dev", "Mover Co");
        var prj = await TestApp.CreateProjectAsync(pm, "Old", "PRJ");
        var abc = await TestApp.CreateProjectAsync(pm, "New", "ABC");
        for (var i = 1; i <= 6; i++)
        {
            await CreateAsync(pm, prj, new { type = "Task", title = $"Filler {i}" });
        }

        await CreateAsync(pm, abc, new { type = "Task", title = "Already there" });
        var seven = await CreateAsync(pm, prj, new { type = "Story", title = "Move me" });
        var sub = await CreateAsync(pm, prj, new { type = "SubTask", title = "Child", parentId = seven });
        // "Ready for QA" (in progress) has no twin in the target once renamed there: falls to that category's first status.
        var target = (await pm.GetFromJsonAsync<JsonElement>($"/api/projects/{abc}")).GetProperty("statuses").EnumerateArray().ToList();
        var abcQa = target.First(s => s.GetProperty("name").GetString() == "Ready for QA");
        var workflow = target.Select(s => new
        {
            id = s.GetProperty("id").GetGuid(),
            name = s.GetProperty("id").GetGuid() == abcQa.GetProperty("id").GetGuid() ? "Testing" : s.GetProperty("name").GetString(),
            category = s.GetProperty("category").GetString(),
        });
        Assert.True((await pm.PutAsJsonAsync($"/api/projects/{abc}/workflow", new { statuses = workflow })).IsSuccessStatusCode);
        await pm.PatchAsJsonAsync($"/api/tickets/{seven}", new { statusId = await StatusIdAsync(pm, prj, "Ready for QA") });

        var move = await pm.PostAsJsonAsync($"/api/tickets/{seven}/move", new { projectId = abc });

        Assert.Equal(HttpStatusCode.OK, move.StatusCode);
        Assert.Equal("ABC-2", (await move.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("key").GetString());
        var byOldKey = await pm.GetFromJsonAsync<JsonElement>("/api/tickets/PRJ-7");
        Assert.Equal("ABC-2", byOldKey.GetProperty("key").GetString());
        var firstInProgress = target.First(s => s.GetProperty("category").GetString() == "InProgress").GetProperty("id").GetGuid();
        Assert.Equal(firstInProgress, byOldKey.GetProperty("statusId").GetGuid());
        Assert.Equal("ABC-3", byOldKey.GetProperty("subTasks")[0].GetProperty("key").GetString());
        Assert.Equal("ABC-3", (await pm.GetFromJsonAsync<JsonElement>("/api/tickets/PRJ-8")).GetProperty("key").GetString());
        Assert.Equal(HttpStatusCode.BadRequest, (await pm.PostAsJsonAsync($"/api/tickets/{sub}/move", new { projectId = prj })).StatusCode);
    }

    [Fact]
    public async Task Links_add_the_reverse_side_and_duplicates_can_close_the_duplicate()
    {
        var pm = await app.SignUpAsync("Lu Pm", "lu@link.dev", "Link Co");
        var projectId = await TestApp.CreateProjectAsync(pm, "Links", "LNK");
        var a = await CreateAsync(pm, projectId, new { type = "Bug", title = "Crash on save" });
        await CreateAsync(pm, projectId, new { type = "Bug", title = "Save crashes" });

        Assert.Equal(HttpStatusCode.NoContent, (await pm.PostAsJsonAsync($"/api/tickets/{a}/links", new { type = "Duplicates", key = "lnk-2", closeDuplicate = true })).StatusCode);

        var one = await pm.GetFromJsonAsync<JsonElement>("/api/tickets/LNK-1");
        var two = await pm.GetFromJsonAsync<JsonElement>("/api/tickets/LNK-2");
        Assert.Equal("Duplicates", one.GetProperty("links")[0].GetProperty("type").GetString());
        Assert.Equal(("DuplicatedBy", "LNK-1"), (two.GetProperty("links")[0].GetProperty("type").GetString(), two.GetProperty("links")[0].GetProperty("ticket").GetProperty("key").GetString()));
        Assert.Equal(await StatusIdAsync(pm, projectId, "Done"), one.GetProperty("statusId").GetGuid());
        // Edge: a ticket can't link to itself.
        Assert.Equal(HttpStatusCode.BadRequest, (await pm.PostAsJsonAsync($"/api/tickets/{a}/links", new { type = "Relates", key = "LNK-1" })).StatusCode);

        var linkId = one.GetProperty("links")[0].GetProperty("id").GetGuid();
        Assert.Equal(HttpStatusCode.NoContent, (await pm.DeleteAsync($"/api/tickets/{a}/links/{linkId}")).StatusCode);
        Assert.Empty((await pm.GetFromJsonAsync<JsonElement>("/api/tickets/LNK-2")).GetProperty("links").EnumerateArray());
    }

    [Fact]
    public async Task Checklist_progress_shows_on_board_rows_and_history_has_old_and_new_values()
    {
        var pm = await app.SignUpAsync("Cy Pm", "cy@check.dev", "Check Co");
        var projectId = await TestApp.CreateProjectAsync(pm, "Lists", "CHK");
        var id = await CreateAsync(pm, projectId, new { type = "Task", title = "Ship" });
        var first = (await (await pm.PostAsJsonAsync($"/api/tickets/{id}/checklist", new { text = "Write notes" })).Content.ReadFromJsonAsync<JsonElement>()).GetProperty("id").GetGuid();
        await pm.PostAsJsonAsync($"/api/tickets/{id}/checklist", new { text = "Tag release" });
        await pm.PatchAsJsonAsync($"/api/tickets/{id}/checklist/{first}", new { done = true, rank = 10.0 });
        await pm.PatchAsJsonAsync($"/api/tickets/{id}", new { priority = "Urgent" });

        var row = (await pm.GetFromJsonAsync<JsonElement[]>($"/api/projects/{projectId}/tickets"))!.Single();
        Assert.Equal((1, 2), (row.GetProperty("checklist").GetProperty("done").GetInt32(), row.GetProperty("checklist").GetProperty("total").GetInt32()));
        var items = (await pm.GetFromJsonAsync<JsonElement>("/api/tickets/CHK-1")).GetProperty("checklist").EnumerateArray().Select(i => i.GetProperty("text").GetString());
        Assert.Equal(["Tag release", "Write notes"], items);
        // Edge: an empty item is refused.
        Assert.Equal(HttpStatusCode.BadRequest, (await pm.PostAsJsonAsync($"/api/tickets/{id}/checklist", new { text = " " })).StatusCode);

        await app.DrainOutboxAsync();
        var change = (await pm.GetFromJsonAsync<JsonElement[]>($"/api/tickets/{id}/activity"))![0].GetProperty("changes")[0];
        Assert.Equal(("Priority", "Medium", "Urgent"), (change.GetProperty("field").GetString(), change.GetProperty("from").GetString(), change.GetProperty("to").GetString()));
    }

    [Fact]
    public async Task Ticking_an_item_someone_deletes_at_the_same_moment_says_so_instead_of_a_server_error()
    {
        var pm = await app.SignUpAsync("Ray Pm", "ray@race.dev", "Race Co");
        var projectId = await TestApp.CreateProjectAsync(pm, "Race", "RAC");
        var id = await CreateAsync(pm, projectId, new { type = "Task", title = "Ship" });
        var item = (await (await pm.PostAsJsonAsync($"/api/tickets/{id}/checklist", new { text = "Gone soon" })).Content.ReadFromJsonAsync<JsonElement>()).GetProperty("id").GetGuid();

        using var scope = app.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<TicketsDbContext>();
        await using var tx = await db.Database.BeginTransactionAsync();
        Assert.Equal(1, await db.Checklist.IgnoreQueryFilters().Where(c => c.Id == item).ExecuteDeleteAsync());
        // The request still sees the item, then its save waits for this transaction's lock.
        var tick = pm.PatchAsJsonAsync($"/api/tickets/{id}/checklist/{item}", new { done = true });
        for (var i = 0; i < 100 && await db.Database.SqlQuery<int>($"SELECT count(*)::int AS \"Value\" FROM pg_locks l JOIN pg_stat_activity a ON a.pid = l.pid WHERE NOT l.granted AND a.datname = current_database()").SingleAsync() == 0; i++)
        {
            await Task.Delay(50);
        }

        await tx.CommitAsync();
        var res = await tick;
        Assert.Equal(HttpStatusCode.Conflict, res.StatusCode);
        Assert.Contains("Someone else just changed or deleted this", await res.Content.ReadAsStringAsync());
    }

    [Fact]
    public async Task Watchers_are_added_on_create_assign_and_comment_and_can_unwatch()
    {
        var pm = await app.SignUpAsync("Wes Pm", "wes@watch.dev", "Watch Co");
        var projectId = await TestApp.CreateProjectAsync(pm, "Watch", "WAT");
        var dev = await app.InviteAndJoinAsync(pm, "Val Dev", "val@watch.dev", Platform.OrgRole.Member);
        await pm.PostAsJsonAsync($"/api/projects/{projectId}/members", new { email = "val@watch.dev", role = "Developer" });
        var devId = (await dev.GetFromJsonAsync<JsonElement>("/api/auth/me")).GetProperty("userId").GetGuid();
        var id = await CreateAsync(pm, projectId, new { type = "Task", title = "Watch me" });
        Assert.True((await pm.GetFromJsonAsync<JsonElement>("/api/tickets/WAT-1")).GetProperty("watching").GetBoolean());
        Assert.False((await dev.GetFromJsonAsync<JsonElement>("/api/tickets/WAT-1")).GetProperty("watching").GetBoolean());

        await pm.PatchAsJsonAsync($"/api/tickets/{id}", new { assigneeUserId = devId });
        Assert.True((await dev.GetFromJsonAsync<JsonElement>("/api/tickets/WAT-1")).GetProperty("watching").GetBoolean());

        Assert.Equal(HttpStatusCode.NoContent, (await pm.DeleteAsync($"/api/tickets/{id}/watch")).StatusCode);
        Assert.False((await pm.GetFromJsonAsync<JsonElement>("/api/tickets/WAT-1")).GetProperty("watching").GetBoolean());
        await pm.PostAsJsonAsync($"/api/tickets/{id}/comments", new { body = "Looks good" });
        Assert.True((await pm.GetFromJsonAsync<JsonElement>("/api/tickets/WAT-1")).GetProperty("watching").GetBoolean());
    }

    [Fact]
    public async Task Clone_copies_with_or_without_sub_tasks()
    {
        var pm = await app.SignUpAsync("Clo Pm", "clo@clone.dev", "Clone Co");
        var projectId = await TestApp.CreateProjectAsync(pm, "Clone", "CLN");
        var story = await CreateAsync(pm, projectId, new { type = "Story", title = "Login", points = 3, labels = new[] { "auth" } });
        await CreateAsync(pm, projectId, new { type = "SubTask", title = "Form", parentId = story });

        var bare = await pm.PostAsJsonAsync($"/api/tickets/{story}/clone", new { });
        var full = await pm.PostAsJsonAsync($"/api/tickets/{story}/clone", new { subTasks = true, attachments = true });

        Assert.Equal(("CLN-3", "CLN-4"), ((await bare.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("key").GetString(), (await full.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("key").GetString()));
        var copy = await pm.GetFromJsonAsync<JsonElement>("/api/tickets/CLN-3");
        Assert.Equal(("Copy of Login", 3m, "auth"), (copy.GetProperty("title").GetString(), copy.GetProperty("points").GetDecimal(), copy.GetProperty("labels")[0].GetString()));
        Assert.Empty(copy.GetProperty("subTasks").EnumerateArray());
        Assert.Equal("Form", (await pm.GetFromJsonAsync<JsonElement>("/api/tickets/CLN-4")).GetProperty("subTasks")[0].GetProperty("title").GetString());
    }

    private static async Task<Guid> CreateAsync(HttpClient client, Guid projectId, object body)
    {
        var res = await client.PostAsJsonAsync($"/api/projects/{projectId}/tickets", body);
        Assert.True(res.StatusCode == HttpStatusCode.Created, await res.Content.ReadAsStringAsync());
        return (await res.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("id").GetGuid();
    }

    private static async Task<Guid> StatusIdAsync(HttpClient client, Guid projectId, string name) =>
        (await client.GetFromJsonAsync<JsonElement>($"/api/projects/{projectId}")).GetProperty("statuses").EnumerateArray()
            .First(s => s.GetProperty("name").GetString() == name).GetProperty("id").GetGuid();
}
