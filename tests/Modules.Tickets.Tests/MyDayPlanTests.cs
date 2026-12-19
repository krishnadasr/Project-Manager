using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Platform;
using TestSupport;
using Tickets.Application;
using Tickets.Domain;

namespace Modules.Tickets.Tests;

/// <summary>Week 8 Task 3 (FR-9): the combined My Day list, its ranking, pins and buckets.</summary>
public sealed class MyDayPlanTests(TestApp app) : IClassFixture<TestApp>
{
    [Fact]
    public async Task Main_ranking_is_pinned_then_blocked_overdue_due_today_then_priority()
    {
        var pm = await app.SignUpAsync("Ria Pm", "ria@day.dev", "Day Co");
        var me = (await pm.GetFromJsonAsync<JsonElement>("/api/auth/me")).GetProperty("userId").GetGuid();
        var projectId = await TestApp.CreateProjectAsync(pm, "Day", "DAY");
        var today = DateOnly.FromDateTime(DateTime.UtcNow);
        await CreateAsync(pm, projectId, new { type = "Task", title = "Low", priority = "Low", assigneeUserId = me });
        await CreateAsync(pm, projectId, new { type = "Task", title = "Urgent", priority = "Urgent", assigneeUserId = me });
        await CreateAsync(pm, projectId, new { type = "Task", title = "Due today", assigneeUserId = me, dueDate = today });
        await CreateAsync(pm, projectId, new { type = "Task", title = "Overdue", assigneeUserId = me, dueDate = today.AddDays(-3) });
        var blocked = await CreateAsync(pm, projectId, new { type = "Task", title = "Blocked", assigneeUserId = me });
        await pm.PatchAsJsonAsync($"/api/tickets/{blocked}", new { blockedReason = "Waiting" });
        var todo = (await (await pm.PostAsJsonAsync("/api/todos", new { title = "Pinned to-do" })).Content.ReadFromJsonAsync<JsonElement>()).GetProperty("id").GetGuid();
        Assert.Equal(HttpStatusCode.NoContent, (await pm.PutAsJsonAsync($"/api/my-day/items/{todo}?today={today:yyyy-MM-dd}", new { pinned = true })).StatusCode);

        var day = await pm.GetFromJsonAsync<JsonElement>($"/api/my-day?today={today:yyyy-MM-dd}");

        Assert.Equal(["Pinned to-do", "Blocked", "Overdue", "Due today", "Urgent", "Low"], day.GetProperty("items").EnumerateArray().Select(i => i.GetProperty("title").GetString()));
        Assert.Equal(["Later", "Today", "Today", "Today", "Later", "Later"], day.GetProperty("items").EnumerateArray().Select(i => i.GetProperty("bucket").GetString()));
    }

    [Fact]
    public void Edge_a_bucket_picked_last_week_resets_to_the_default_this_week()
    {
        var todo = Guid.CreateVersion7();
        var monday = MyDayPlanner.WeekStart(new DateOnly(2026, 12, 23));
        Assert.Equal(new DateOnly(2026, 12, 21), monday);

        var items = MyDayPlanner.Plan(
            [new MyDayItem("Todo", todo, null, null, "Plan sprint", null, null, Priority.Medium, null, null, null, null, null, null)],
            new Dictionary<Guid, MyDayPlan> { [todo] = new() { ItemId = todo, Bucket = MyDayBucket.Today, Week = monday.AddDays(-7) } },
            monday);
        Assert.Equal(MyDayBucket.Later, items.Single().Bucket);
        Assert.Equal(MyDayBucket.ThisWeek, MyDayPlanner.DefaultBucket(items.Single() with { DueDate = monday.AddDays(6) }, monday));
    }

    [Fact]
    public async Task Reviews_requested_and_unread_mentions_join_the_list()
    {
        var pm = await app.SignUpAsync("Rex Pm", "rex@day.dev", "Review Co");
        var projectId = await TestApp.CreateProjectAsync(pm, "Rev", "REV");
        var dev = await app.InviteAndJoinAsync(pm, "Ren Dev", "ren@day.dev", OrgRole.Member);
        await pm.PostAsJsonAsync($"/api/projects/{projectId}/members", new { email = "ren@day.dev", role = "Developer" });
        var devId = (await dev.GetFromJsonAsync<JsonElement>("/api/auth/me")).GetProperty("userId").GetGuid();
        var id = await CreateAsync(pm, projectId, new { type = "Task", title = "Review my PR" });
        var inReview = (await pm.GetFromJsonAsync<JsonElement>($"/api/projects/{projectId}")).GetProperty("statuses").EnumerateArray()
            .First(s => s.GetProperty("name").GetString() == "In review").GetProperty("id").GetGuid();
        await pm.PatchAsJsonAsync($"/api/tickets/{id}", new { statusId = inReview });
        Assert.Equal(HttpStatusCode.NoContent, (await pm.PostAsJsonAsync($"/api/tickets/{id}/watchers", new { userId = devId, reviewer = true })).StatusCode);
        await pm.PostAsJsonAsync($"/api/tickets/{id}/comments", new { body = "@Ren please look", mentions = new[] { devId } });
        await app.DrainOutboxAsync();

        var kinds = (await dev.GetFromJsonAsync<JsonElement>("/api/my-day")).GetProperty("items").EnumerateArray()
            .Select(i => (i.GetProperty("kind").GetString(), i.GetProperty("key").GetString())).ToList();

        Assert.Contains(("Review", "REV-1"), kinds);
        Assert.Contains(("Mention", "REV-1"), kinds);
    }

    private static async Task<Guid> CreateAsync(HttpClient client, Guid projectId, object body)
    {
        var res = await client.PostAsJsonAsync($"/api/projects/{projectId}/tickets", body);
        Assert.True(res.StatusCode == HttpStatusCode.Created, await res.Content.ReadAsStringAsync());
        return (await res.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("id").GetGuid();
    }
}
