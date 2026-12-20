using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Platform;
using TestSupport;

namespace Modules.Tickets.Tests;

/// <summary>FR-7: blocked flag with reason and "blocked by", My Day sections, Pulse counts, QA pass/fail.</summary>
public sealed class BlockersTests(TestApp app) : IClassFixture<TestApp>
{
    [Fact]
    public async Task Blocked_ticket_shows_in_my_day_and_pulse_until_unblocked()
    {
        var pm = await app.SignUpAsync("Bo Pm", "bo@block.dev", "Block Co");
        var me = (await pm.GetFromJsonAsync<JsonElement>("/api/auth/me")).GetProperty("userId").GetGuid();
        var projectId = await TestApp.CreateProjectAsync(pm, "Payments", "PAY");
        var api = await CreateAsync(pm, projectId, "Payment API", me);
        await CreateAsync(pm, projectId, "Keys from client", me);
        var today = DateOnly.FromDateTime(DateTime.UtcNow);
        await CreateAsync(pm, projectId, "Due now", me, today);

        var block = await pm.PatchAsJsonAsync($"/api/tickets/{api}", new { blockedReason = "Waiting for API keys", blockedByKey = "pay-2" });
        Assert.Equal(HttpStatusCode.NoContent, block.StatusCode);

        var detail = await pm.GetFromJsonAsync<JsonElement>("/api/tickets/PAY-1");
        Assert.Equal("Waiting for API keys", detail.GetProperty("blockedReason").GetString());
        Assert.Equal("PAY-2", detail.GetProperty("blockedBy").GetProperty("key").GetString());

        var day = await pm.GetFromJsonAsync<JsonElement>($"/api/my-day?today={today:yyyy-MM-dd}");
        Assert.Equal(["PAY-1"], Keys(day, "blocked"));
        Assert.Equal(["PAY-3"], Keys(day, "due"));
        Assert.Equal(["PAY-2"], Keys(day, "open"));
        var pulse = await pm.GetFromJsonAsync<JsonElement>($"/api/pulse?today={today:yyyy-MM-dd}");
        Assert.Equal((1, 1, 0), (pulse.GetProperty("blocked").GetInt32(), pulse.GetProperty("dueToday").GetInt32(), pulse.GetProperty("overdue").GetInt32()));

        Assert.Equal(HttpStatusCode.NoContent, (await pm.PatchAsJsonAsync($"/api/tickets/{api}", new { blockedReason = (string?)null })).StatusCode);
        var after = await pm.GetFromJsonAsync<JsonElement>($"/api/my-day?today={today:yyyy-MM-dd}");
        Assert.Empty(Keys(after, "blocked"));
        Assert.Equal(JsonValueKind.Null, (await pm.GetFromJsonAsync<JsonElement>("/api/tickets/PAY-1")).GetProperty("blockedBy").ValueKind);
    }

    [Fact]
    public async Task Qa_fail_needs_a_note_and_moves_to_Reopened()
    {
        var pm = await app.SignUpAsync("Quinn Pm", "quinn@block.dev", "QA Co");
        var projectId = await TestApp.CreateProjectAsync(pm, "Web", "WEB");
        var tester = await app.InviteAndJoinAsync(pm, "Tess Tester", "tess@block.dev", OrgRole.Member);
        await pm.PostAsJsonAsync($"/api/projects/{projectId}/members", new { email = "tess@block.dev", role = "Tester" });
        var dev = await app.InviteAndJoinAsync(pm, "Dev Dan", "dan@block.dev", OrgRole.Member);
        await pm.PostAsJsonAsync($"/api/projects/{projectId}/members", new { email = "dan@block.dev", role = "Developer" });
        var id = await CreateAsync(pm, projectId, "Search filters", null);
        var statuses = (await pm.GetFromJsonAsync<JsonElement>($"/api/projects/{projectId}")).GetProperty("statuses").EnumerateArray()
            .ToDictionary(s => s.GetProperty("name").GetString()!, s => s.GetProperty("id").GetGuid());

        // Not in Ready for QA yet → 409.
        Assert.Equal(HttpStatusCode.Conflict, (await tester.PostAsJsonAsync($"/api/tickets/{id}/qa", new { result = "Pass" })).StatusCode);
        await pm.PatchAsJsonAsync($"/api/tickets/{id}", new { statusId = statuses["Ready for QA"] });

        var testerDay = await tester.GetFromJsonAsync<JsonElement>("/api/my-day");
        Assert.Equal(["WEB-1"], Keys(testerDay, "readyForQa"));
        Assert.Equal(HttpStatusCode.Forbidden, (await dev.PostAsJsonAsync($"/api/tickets/{id}/qa", new { result = "Pass" })).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await tester.PostAsJsonAsync($"/api/tickets/{id}/qa", new { result = "Fail", note = " " })).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, (await tester.PostAsJsonAsync($"/api/tickets/{id}/qa", new { result = "Fail", note = "Filter resets on back" })).StatusCode);

        var t = await pm.GetFromJsonAsync<JsonElement>("/api/tickets/WEB-1");
        Assert.Equal(statuses["Reopened"], t.GetProperty("statusId").GetGuid()); // week 9 (FR-14.4): Fail → Reopened
        await app.DrainOutboxAsync();
        var activity = await pm.GetFromJsonAsync<JsonElement[]>($"/api/tickets/{id}/activity");
        Assert.Contains(activity![0].GetProperty("changes").EnumerateArray(), c => c.GetProperty("to").GetString() == "Failed: Filter resets on back");
    }

    private static string[] Keys(JsonElement day, string section) =>
        [.. day.GetProperty(section).EnumerateArray().Select(i => i.GetProperty("key").GetString()!)];

    private static async Task<Guid> CreateAsync(HttpClient client, Guid projectId, string title, Guid? assignee, DateOnly? due = null)
    {
        var res = await client.PostAsJsonAsync($"/api/projects/{projectId}/tickets", new { type = "Task", title, assigneeUserId = assignee, dueDate = due });
        Assert.Equal(HttpStatusCode.Created, res.StatusCode);
        return (await res.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("id").GetGuid();
    }
}
