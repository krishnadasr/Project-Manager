using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.Extensions.DependencyInjection;
using Platform;
using TestSupport;
using Tickets.Domain;

namespace Modules.Tickets.Tests;

/// <summary>Week 9: required smoke cases (escalation clock, pass rate), QA flow (versions, failed → bug, readiness) and the escalation job.</summary>
public sealed class Week9QaEscalationTests(TestApp app) : IClassFixture<TestApp>
{
    private static readonly DayOfWeek[] MonFri = [DayOfWeek.Monday, DayOfWeek.Tuesday, DayOfWeek.Wednesday, DayOfWeek.Thursday, DayOfWeek.Friday];
    private const string Zone = "Asia/Kolkata";

    /// <summary>Fri 15 Jan 2027 10:00 project time, as an instant.</summary>
    private static readonly DateTimeOffset Blocked = new(2027, 1, 15, 10, 0, 0, TimeSpan.FromHours(5.5));

    [Fact]
    public void Escalation_main_level_1_Tue_19_Jan_level_2_Thu_21_Jan_at_10()
    {
        Assert.Equal(new DateTimeOffset(2027, 1, 19, 10, 0, 0, TimeSpan.FromHours(5.5)), Escalation.At(Blocked, 2, MonFri, [], Zone));
        Assert.Equal(new DateTimeOffset(2027, 1, 21, 10, 0, 0, TimeSpan.FromHours(5.5)), Escalation.At(Blocked, 4, MonFri, [], Zone));
        Assert.Equal(1, Escalation.LevelAt(Blocked, new DateTimeOffset(2027, 1, 19, 10, 0, 0, TimeSpan.FromHours(5.5)), 2, MonFri, [], Zone));
        Assert.Equal(0, Escalation.LevelAt(Blocked, new DateTimeOffset(2027, 1, 19, 9, 59, 0, TimeSpan.FromHours(5.5)), 2, MonFri, [], Zone));
    }

    [Fact]
    public void Escalation_edge_holiday_Mon_18_Jan_moves_level_1_to_Wed_20_Jan()
    {
        Assert.Equal(new DateTimeOffset(2027, 1, 20, 10, 0, 0, TimeSpan.FromHours(5.5)), Escalation.At(Blocked, 2, MonFri, [new DateOnly(2027, 1, 18)], Zone));
    }

    [Fact]
    public void Pass_rate_main_15_pass_3_fail_1_blocked_1_skipped_is_78_9_and_not_ready()
    {
        TestResultStatus[] results =
        [
            .. Enumerable.Repeat(TestResultStatus.Passed, 15), .. Enumerable.Repeat(TestResultStatus.Failed, 3), TestResultStatus.Blocked, TestResultStatus.Skipped,
        ];
        var progress = QaMath.Progress(results);
        Assert.Equal(78.9m, progress.PassRate);
        Assert.Equal(ReadinessVerdict.NotReady, QaMath.Verdict(0, 0, progress.PassRate, new ReadinessThresholds()));
        // Edge: "not run" stays in the denominator.
        Assert.Equal(50m, QaMath.Progress([TestResultStatus.Passed, TestResultStatus.NotRun]).PassRate);
    }

    [Fact]
    public async Task Edited_case_bumps_version_old_run_keeps_its_copy_and_failure_files_a_prefilled_linked_bug()
    {
        var pm = await app.SignUpAsync("Qa Pm", "pm@qa9.dev", "QA Nine");
        var projectId = await TestApp.CreateProjectAsync(pm, "Shop", "SHP");
        var tester = await app.InviteAndJoinAsync(pm, "Tia Tester", "tia@qa9.dev", OrgRole.Member);
        await pm.PostAsJsonAsync($"/api/projects/{projectId}/members", new { email = "tia@qa9.dev", role = "Tester" });
        var story = await Id(await pm.PostAsJsonAsync($"/api/projects/{projectId}/tickets", new { type = "Story", title = "Checkout" }));
        var release = await Id(await pm.PostAsJsonAsync($"/api/projects/{projectId}/milestones", new { name = "v1.0", type = "Release" }));
        var qa = $"/api/projects/{projectId}/qa";

        var suite = await Id(await tester.PostAsJsonAsync($"{qa}/suites", new { name = "Checkout" }));
        var caseId = await Id(await tester.PostAsJsonAsync($"{qa}/cases", new
        {
            title = "Pay with card", suiteId = suite, steps = new[] { "Add item", "Pay" }, expected = "Order placed", priority = "Urgent", tags = new[] { "Smoke" }, storyIds = new[] { story },
        }));
        var run = await Id(await tester.PostAsJsonAsync($"{qa}/runs", new { name = "RC1", milestoneId = release, environment = "Chrome 140", tags = new[] { "smoke" } }));

        var edit = await tester.PutAsJsonAsync($"{qa}/cases/{caseId}", new { title = "Pay with card", suiteId = suite, steps = new[] { "Add item", "Pay", "See receipt" }, expected = "Order placed", priority = "Urgent", storyIds = new[] { story } });
        Assert.Equal(2, (await edit.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("version").GetInt32());

        var result = (await tester.GetFromJsonAsync<JsonElement>($"{qa}/runs/{run}")).GetProperty("results")[0];
        Assert.Equal(1, result.GetProperty("caseVersion").GetInt32());
        Assert.Equal(2, result.GetProperty("steps").GetArrayLength());
        var resultId = result.GetProperty("id").GetGuid();
        Assert.Equal(HttpStatusCode.Conflict, (await tester.PostAsync($"{qa}/runs/{run}/results/{resultId}/bug", null)).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, (await tester.PutAsJsonAsync($"{qa}/runs/{run}/results/{resultId}", new { status = "Failed", comment = "Spinner never stops" })).StatusCode);

        var bug = await tester.PostAsync($"{qa}/runs/{run}/results/{resultId}/bug", null);
        Assert.Equal(HttpStatusCode.Created, bug.StatusCode);
        var key = (await bug.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("key").GetString();
        var ticket = await pm.GetFromJsonAsync<JsonElement>($"/api/tickets/{key}");
        Assert.Equal("Bug", ticket.GetProperty("type").GetString());
        Assert.Equal("1. Add item\n2. Pay", ticket.GetProperty("steps").GetString());
        Assert.Equal("Order placed", ticket.GetProperty("expected").GetString());
        Assert.Equal("Spinner never stops", ticket.GetProperty("actual").GetString());
        Assert.Equal("Chrome 140", ticket.GetProperty("environment").GetString());
        Assert.Equal("Critical", ticket.GetProperty("severity").GetString());
        Assert.Contains(ticket.GetProperty("links").EnumerateArray(), l => l.GetProperty("ticket").GetProperty("key").GetString() == "SHP-1");
        Assert.Equal(key, (await tester.GetFromJsonAsync<JsonElement>($"{qa}/runs/{run}")).GetProperty("results")[0].GetProperty("bug").GetProperty("key").GetString());

        var readiness = await pm.GetFromJsonAsync<JsonElement>($"/api/projects/{projectId}/milestones/{release}/readiness");
        Assert.Equal(1, readiness.GetProperty("openBugs").GetProperty("Critical").GetInt32());
        Assert.Equal(0m, readiness.GetProperty("latestRun").GetProperty("progress").GetProperty("passRate").GetDecimal());
        Assert.Equal("NotReady", readiness.GetProperty("verdict").GetString());
    }

    [Fact]
    public async Task Blocked_ticket_escalates_to_team_lead_then_pm_once_each_and_unblocking_clears_it()
    {
        var pm = await app.SignUpAsync("Esc Pm", "pm@esc9.dev", "Esc Nine");
        var projectId = await TestApp.CreateProjectAsync(pm, "Ops", "OPS");
        var lead = await app.InviteAndJoinAsync(pm, "Lee Lead", "lee@esc9.dev", OrgRole.Member);
        await pm.PostAsJsonAsync($"/api/projects/{projectId}/members", new { email = "lee@esc9.dev", role = "TeamLead" });
        var id = await Id(await pm.PostAsJsonAsync($"/api/projects/{projectId}/tickets", new { type = "Task", title = "Deploy" }));
        await pm.PatchAsJsonAsync($"/api/tickets/{id}", new { blockedReason = "No credentials" });

        await RunJobsAsync(DateTimeOffset.UtcNow.AddDays(30));
        await RunJobsAsync(DateTimeOffset.UtcNow.AddDays(31)); // a second pass sends nothing new
        await app.DrainOutboxAsync();

        Assert.Equal(2, (await pm.GetFromJsonAsync<JsonElement>("/api/tickets/OPS-1")).GetProperty("escalationLevel").GetInt32());
        Assert.Single(await Escalations(lead));
        Assert.Single(await Escalations(pm));
        Assert.Equal(1, (await pm.GetFromJsonAsync<JsonElement>("/api/pulse")).GetProperty("escalated").GetInt32());

        await pm.PatchAsJsonAsync($"/api/tickets/{id}", new { blockedReason = (string?)null });
        Assert.Equal(0, (await pm.GetFromJsonAsync<JsonElement>("/api/tickets/OPS-1")).GetProperty("escalationLevel").GetInt32());
    }

    private async Task RunJobsAsync(DateTimeOffset now)
    {
        foreach (var job in app.Services.GetServices<IHourlyJob>())
        {
            await job.RunAsync(now, default);
        }
    }

    private static async Task<JsonElement[]> Escalations(HttpClient client) =>
        [.. (await client.GetFromJsonAsync<JsonElement[]>("/api/notifications"))!.Where(n => n.GetProperty("kind").GetString() == "Escalated")];

    private static async Task<Guid> Id(HttpResponseMessage res)
    {
        Assert.True(res.IsSuccessStatusCode, $"{res.RequestMessage?.RequestUri} → {(int)res.StatusCode} {await res.Content.ReadAsStringAsync()}");
        return (await res.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("id").GetGuid();
    }
}
