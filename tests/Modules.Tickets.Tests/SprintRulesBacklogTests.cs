using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Platform;
using Projects.Domain;
using Tickets.Application;
using TestSupport;

namespace Modules.Tickets.Tests;

/// <summary>Milestone 2: the deferred Week 3 sprint and Week 5 health cases from TEST-PLAN.md (dates, numbers and rules).</summary>
public sealed class SprintRulesBacklogTests(TestApp app) : IClassFixture<TestApp>
{
    private static readonly DayOfWeek[] MonToFri = [DayOfWeek.Monday, DayOfWeek.Tuesday, DayOfWeek.Wednesday, DayOfWeek.Thursday, DayOfWeek.Friday];

    [Fact]
    public void Two_weeks_from_Mon_4_Jan_2027_ends_Sun_17_Jan_with_10_working_days_and_3_days_from_Fri_8_Jan_ends_Sun_10_Jan()
    {
        var end = SprintCalendar.End(new DateOnly(2027, 1, 4), 14);
        Assert.Equal(new DateOnly(2027, 1, 17), end);
        Assert.Equal(10, SprintCalendar.WorkingDayCount(new DateOnly(2027, 1, 4), end, MonToFri, []));
        Assert.Equal(new DateOnly(2027, 1, 10), SprintCalendar.End(new DateOnly(2027, 1, 8), 3));
        Assert.Equal([false, true, true, false], new[] { 2, 3, 42, 43 }.Select(SprintCalendar.IsValidLength));
    }

    [Fact]
    public void Ideal_line_burns_30_points_3_per_working_day_and_is_flat_on_weekends_and_holidays()
    {
        var ideal = SprintCalendar.Ideal(30, new DateOnly(2027, 1, 4), new DateOnly(2027, 1, 17), MonToFri, []);
        Assert.Equal([27m, 24m, 21m, 18m, 15m, 15m, 15m, 12m, 9m, 6m, 3m, 0m, 0m, 0m], ideal.Select(d => d.Remaining));

        var holiday = SprintCalendar.Ideal(30, new DateOnly(2027, 1, 4), new DateOnly(2027, 1, 17), MonToFri, [new DateOnly(2027, 1, 6)]);
        Assert.Equal(holiday[1].Remaining, holiday[2].Remaining); // Wed 6 Jan holiday: flat
        Assert.Equal(0m, holiday[^1].Remaining);
    }

    [Fact]
    public void Health_perfect_sprint_is_100_Healthy_and_zero_verified_gives_no_reopen_deduction()
    {
        var r = HealthScore.Compute(new HealthInput(true, 10, 30, 15, 15, 0, 0, 0, 0));
        Assert.Equal((100, "Healthy"), (r.Score, r.Band));
        Assert.Empty(r.Lines);
    }

    [Fact]
    public void Health_without_a_sprint_needs_5_open_tickets()
    {
        Assert.Null(HealthScore.Compute(new HealthInput(false, 4, 0, 0, 0, 0, 0, 0, 0)).Score);
        Assert.Equal(HealthScore.NoData, HealthScore.Compute(new HealthInput(false, 4, 0, 0, 0, 0, 0, 0, 0)).Band);
        Assert.Equal(100, HealthScore.Compute(new HealthInput(false, 5, 0, 0, 0, 0, 0, 0, 0)).Score);
    }

    [Fact]
    public void Health_slip_exactly_10_percent_costs_0_and_11_percent_costs_1()
    {
        Assert.Equal(100, HealthScore.Compute(new HealthInput(true, 10, 100, 50, 60, 0, 0, 0, 0)).Score);
        Assert.Equal(99, HealthScore.Compute(new HealthInput(true, 10, 100, 50, 61, 0, 0, 0, 0)).Score);
    }

    [Fact]
    public void Health_band_edges_80_79_60_59() =>
        Assert.Equal(["Healthy", "At risk", "At risk", "Off track"], new[] { 80, 79, 60, 59 }.Select(HealthScore.Band));

    [Fact]
    public async Task Custom_sprint_lengths_of_2_and_43_days_are_rejected_in_settings_create_and_edit()
    {
        var (pm, projectId) = await ProjectAsync("len");
        foreach (var days in new[] { 2, 43 })
        {
            var res = await pm.PutAsJsonAsync($"/api/projects/{projectId}/sprint-settings", new
            {
                sprintLengthWeeks = 2, sprintCustomDays = days, sprintStartDay = "Monday", workingDays = new[] { "Monday" }, sprintNamePattern = "S{n}", carryOver = "Ask",
            });
            Assert.Equal(HttpStatusCode.BadRequest, res.StatusCode);
        }

        var start = new DateOnly(2027, 3, 1);
        Assert.Equal(HttpStatusCode.BadRequest, (await pm.PostAsJsonAsync($"/api/projects/{projectId}/sprints", new { startDate = start, endDate = start.AddDays(1) })).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await pm.PostAsJsonAsync($"/api/projects/{projectId}/sprints", new { startDate = start, endDate = start.AddDays(42) })).StatusCode);
        var sprintId = await SprintAsync(pm, projectId, start, start.AddDays(13));
        Assert.Equal(HttpStatusCode.BadRequest, (await pm.PutAsJsonAsync($"/api/projects/{projectId}/sprints/{sprintId}", new { name = "S1", startDate = start, endDate = start.AddDays(42) })).StatusCode);
    }

    [Fact]
    public async Task Starting_a_second_sprint_while_one_is_active_is_409_with_the_message()
    {
        var (pm, projectId) = await ProjectAsync("one");
        var today = DateOnly.FromDateTime(DateTime.UtcNow);
        var first = await SprintAsync(pm, projectId, today, today.AddDays(13));
        var second = await SprintAsync(pm, projectId, today.AddDays(14), today.AddDays(27));
        Assert.Equal(HttpStatusCode.NoContent, (await pm.PostAsync($"/api/projects/{projectId}/sprints/{first}/start", null)).StatusCode);

        var res = await pm.PostAsync($"/api/projects/{projectId}/sprints/{second}/start", null);

        Assert.Equal(HttpStatusCode.Conflict, res.StatusCode);
        Assert.Contains("Sprint 1 is still active. Complete it before starting another sprint.", await res.Content.ReadAsStringAsync());
    }

    [Fact]
    public async Task Carry_over_to_next_sprint_creates_it_and_the_completed_sprint_keeps_its_numbers()
    {
        var (pm, projectId) = await ProjectAsync("cry");
        var today = DateOnly.FromDateTime(DateTime.UtcNow);
        var sprintId = await SprintAsync(pm, projectId, today, today.AddDays(13));
        var a = await TicketAsync(pm, projectId, 3, sprintId);
        var b = await TicketAsync(pm, projectId, 5, sprintId);
        var c = await TicketAsync(pm, projectId, 2, sprintId);
        await pm.PostAsync($"/api/projects/{projectId}/sprints/{sprintId}/start", null);
        await pm.PatchAsJsonAsync($"/api/tickets/{c}", new { statusId = await DoneAsync(pm, projectId) });
        await app.DrainOutboxAsync();

        Assert.Equal(HttpStatusCode.OK, (await pm.PostAsJsonAsync($"/api/projects/{projectId}/sprints/{sprintId}/complete", new { carryOver = "NextSprint" })).StatusCode);

        var backlog = await pm.GetFromJsonAsync<JsonElement>($"/api/projects/{projectId}/backlog");
        var next = Assert.Single(backlog.GetProperty("sprints").EnumerateArray());
        Assert.Equal("Sprint 2", next.GetProperty("name").GetString());
        Assert.Equal([a, b], next.GetProperty("tickets").EnumerateArray().Select(t => t.GetProperty("id").GetGuid()).Order());
        Assert.Equal(2m, backlog.GetProperty("capacity").GetDecimal()); // done points of the completed sprint
        var all = await pm.GetFromJsonAsync<JsonElement[]>($"/api/projects/{projectId}/sprints");
        Assert.Equal("Completed", all!.Single(s => s.GetProperty("id").GetGuid() == sprintId).GetProperty("status").GetString());
    }

    [Fact]
    public async Task Editing_an_end_date_shifts_later_planned_sprints_and_a_completed_sprint_is_409()
    {
        var (pm, projectId) = await ProjectAsync("edt");
        var start = new DateOnly(2027, 3, 1);
        var first = await SprintAsync(pm, projectId, start, start.AddDays(13));
        var second = await SprintAsync(pm, projectId, start.AddDays(14), start.AddDays(27));

        Assert.Equal(HttpStatusCode.NoContent, (await pm.PutAsJsonAsync($"/api/projects/{projectId}/sprints/{first}", new { name = "Renamed", startDate = start, endDate = start.AddDays(16) })).StatusCode);

        var sprints = await pm.GetFromJsonAsync<JsonElement[]>($"/api/projects/{projectId}/sprints");
        var moved = sprints!.Single(s => s.GetProperty("id").GetGuid() == second);
        Assert.Equal(start.AddDays(17).ToString("yyyy-MM-dd"), moved.GetProperty("startDate").GetString());
        Assert.Equal(start.AddDays(30).ToString("yyyy-MM-dd"), moved.GetProperty("endDate").GetString());

        var today = DateOnly.FromDateTime(DateTime.UtcNow);
        var (pm2, p2) = await ProjectAsync("edc");
        var done = await SprintAsync(pm2, p2, today, today.AddDays(13));
        await pm2.PostAsync($"/api/projects/{p2}/sprints/{done}/start", null);
        await pm2.PostAsJsonAsync($"/api/projects/{p2}/sprints/{done}/complete", new { carryOver = "Backlog" });
        Assert.Equal(HttpStatusCode.Conflict, (await pm2.PutAsJsonAsync($"/api/projects/{p2}/sprints/{done}", new { name = "X", startDate = today, endDate = today.AddDays(13) })).StatusCode);
    }

    [Fact]
    public async Task A_ticket_cannot_join_a_completed_sprint_or_another_project_sprint_and_a_Developer_gets_403()
    {
        var (pm, projectId) = await ProjectAsync("join");
        var other = await TestApp.CreateProjectAsync(pm, "Other", "OTH");
        var today = DateOnly.FromDateTime(DateTime.UtcNow);
        var done = await SprintAsync(pm, projectId, today, today.AddDays(13));
        await pm.PostAsync($"/api/projects/{projectId}/sprints/{done}/start", null);
        await pm.PostAsJsonAsync($"/api/projects/{projectId}/sprints/{done}/complete", new { carryOver = "Backlog" });
        var foreign = await SprintAsync(pm, other, today, today.AddDays(13));
        var planned = await SprintAsync(pm, projectId, today.AddDays(14), today.AddDays(27));
        var ticket = await TicketAsync(pm, projectId, 1);

        Assert.False((await pm.PatchAsJsonAsync($"/api/tickets/{ticket}", new { sprintId = done })).IsSuccessStatusCode);
        Assert.False((await pm.PatchAsJsonAsync($"/api/tickets/{ticket}", new { sprintId = foreign })).IsSuccessStatusCode);

        var dev = await app.InviteAndJoinAsync(pm, "Dev Join", "dev@join.dev", OrgRole.Member);
        await pm.PostAsJsonAsync($"/api/projects/{projectId}/members", new { email = "dev@join.dev", role = "Developer" });
        Assert.Equal(HttpStatusCode.Forbidden, (await dev.PatchAsJsonAsync($"/api/tickets/{ticket}", new { sprintId = planned })).StatusCode);
    }

    [Fact]
    public async Task Hours_only_project_scores_slip_and_scope_in_hours()
    {
        var (pm, projectId) = await ProjectAsync("hrs");
        await pm.PutAsJsonAsync($"/api/projects/{projectId}/estimation", new { estimates = "HoursOnly", pointScale = "Fibonacci" });
        var today = DateOnly.FromDateTime(DateTime.UtcNow);
        var sprintId = await SprintAsync(pm, projectId, today, today.AddDays(13));
        await HoursTicketAsync(pm, projectId, 10, sprintId);
        await HoursTicketAsync(pm, projectId, 10, sprintId);
        await pm.PostAsync($"/api/projects/{projectId}/sprints/{sprintId}/start", null);
        await HoursTicketAsync(pm, projectId, 10, sprintId); // +50% scope after the start
        await app.DrainOutboxAsync();

        var health = await pm.GetFromJsonAsync<JsonElement>($"/api/projects/{projectId}/health");

        var scope = health.GetProperty("lines").EnumerateArray().Single(l => l.GetProperty("factor").GetString() == "Scope");
        Assert.Equal(20, scope.GetProperty("points").GetInt32()); // (50 − 10) ÷ 2
    }

    private async Task<(HttpClient Pm, Guid ProjectId)> ProjectAsync(string tag)
    {
        var pm = await app.SignUpAsync("Sam Sprint", $"sam@{tag}.sr.dev", $"Sprint {tag}");
        return (pm, await TestApp.CreateProjectAsync(pm, "Sprinted", tag.ToUpperInvariant()));
    }

    private static async Task<Guid> SprintAsync(HttpClient pm, Guid projectId, DateOnly start, DateOnly end)
    {
        var res = await pm.PostAsJsonAsync($"/api/projects/{projectId}/sprints", new { startDate = start, endDate = end });
        Assert.Equal(HttpStatusCode.Created, res.StatusCode);
        return (await res.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("id").GetGuid();
    }

    private static async Task<Guid> TicketAsync(HttpClient pm, Guid projectId, decimal points, Guid? sprintId = null)
    {
        var id = (await (await pm.PostAsJsonAsync($"/api/projects/{projectId}/tickets", new { type = "Task", title = "Work", points })).Content.ReadFromJsonAsync<JsonElement>()).GetProperty("id").GetGuid();
        if (sprintId is not null)
        {
            Assert.Equal(HttpStatusCode.NoContent, (await pm.PatchAsJsonAsync($"/api/tickets/{id}", new { sprintId })).StatusCode);
        }

        return id;
    }

    private static async Task HoursTicketAsync(HttpClient pm, Guid projectId, decimal hours, Guid sprintId)
    {
        var id = (await (await pm.PostAsJsonAsync($"/api/projects/{projectId}/tickets", new { type = "Task", title = "Hours", hours })).Content.ReadFromJsonAsync<JsonElement>()).GetProperty("id").GetGuid();
        Assert.Equal(HttpStatusCode.NoContent, (await pm.PatchAsJsonAsync($"/api/tickets/{id}", new { sprintId })).StatusCode);
    }

    private static async Task<Guid> DoneAsync(HttpClient pm, Guid projectId) =>
        (await pm.GetFromJsonAsync<JsonElement>($"/api/projects/{projectId}")).GetProperty("statuses").EnumerateArray().Last().GetProperty("id").GetGuid();
}
