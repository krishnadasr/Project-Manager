using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Orgs.Application;
using Platform;
using TestSupport;
using Tickets.Domain;

namespace Modules.Tickets.Tests;

/// <summary>Week 12: capacity maths, the over-capacity warning, suggestions, points before a sprint, CSV import and export.</summary>
public sealed class Week12WorkloadTests(TestApp app) : IClassFixture<TestApp>
{
    [Fact]
    public void Two_week_sprint_with_one_holiday_and_one_day_leave_gives_51_2_hours_and_60_planned_is_117_2_percent()
    {
        DayOfWeek[] week = [DayOfWeek.Monday, DayOfWeek.Tuesday, DayOfWeek.Wednesday, DayOfWeek.Thursday, DayOfWeek.Friday];
        var start = new DateOnly(2027, 1, 4); // a Monday
        Leave[] leave = [new(Guid.NewGuid(), start.AddDays(2), start.AddDays(2), false)];

        var days = Capacity.Days(start, start.AddDays(13), week, [start.AddDays(8)], leave);
        var hours = Capacity.Hours(days, 40, week.Length, 0.8m);

        Assert.Equal(8, days);
        Assert.Equal(51.2m, hours);
        Assert.Equal(117.2m, Capacity.Percent(60, hours));
    }

    [Fact]
    public async Task Sixty_hours_in_that_sprint_warns_with_the_numbers_but_the_assignment_goes_through_and_is_logged()
    {
        var pm = await app.SignUpAsync("Pam Plan", "pam@w12.dev", "Plan Co");
        var projectId = await TestApp.CreateProjectAsync(pm, "Plan", "PL");
        var start = NextMonday();
        // The org's holiday reaches the project, which inherits the calendar.
        await Ok(await pm.PutAsJsonAsync("/api/org/settings", new { name = "Plan Co", timeZone = "Asia/Kolkata", workingDays = new[] { 1, 2, 3, 4, 5 }, holidays = new[] { start.AddDays(8) } }));
        var asha = await app.InviteAndJoinAsync(pm, "Asha Dev", "asha@w12.dev", OrgRole.Member);
        await Ok(await pm.PostAsJsonAsync($"/api/projects/{projectId}/members", new { email = "asha@w12.dev", role = "Developer" }));
        await app.DrainOutboxAsync();
        await Ok(await asha.PostAsJsonAsync("/api/me/time-off", new { startDate = start.AddDays(2), endDate = start.AddDays(2), reason = "Doctor" }));
        var ashaId = (await asha.GetFromJsonAsync<JsonElement>("/api/auth/me")).GetProperty("userId").GetGuid();
        var sprint = await Json(await pm.PostAsJsonAsync($"/api/projects/{projectId}/sprints", new { startDate = start, endDate = start.AddDays(13) }));
        var ticketId = await TicketAsync(pm, projectId, new { type = "Task", title = "Big rewrite", hours = 60 });
        await Ok(await Patch(pm, ticketId, new { sprintId = sprint.GetProperty("id").GetGuid() }));

        var option = (await pm.GetFromJsonAsync<JsonElement[]>($"/api/projects/{projectId}/assignees?ticketId={ticketId}"))!.Single(o => o.GetProperty("userId").GetGuid() == ashaId);
        Assert.Equal(51.2m, option.GetProperty("free").GetDecimal());
        Assert.StartsWith("117.2% of 51.2 h", option.GetProperty("warning").GetString());
        Assert.Equal(JsonValueKind.Null, option.GetProperty("reason").ValueKind); // never suggest someone it doesn't fit

        await Ok(await Patch(pm, ticketId, new { assigneeUserId = ashaId }));
        await app.DrainOutboxAsync();
        Assert.Contains("117.2% of 51.2 h", await pm.GetStringAsync($"/api/tickets/{ticketId}/activity"));

        var load = (await pm.GetFromJsonAsync<JsonElement>($"/api/projects/{projectId}/backlog")).GetProperty("sprints")[0].GetProperty("load").EnumerateArray()
            .Single(p => p.GetProperty("userId").GetGuid() == ashaId);
        Assert.Equal((60m, 51.2m), (load.GetProperty("planned").GetDecimal(), load.GetProperty("available").GetDecimal()));

        // The heatmap splits the same work over the two weeks; a Developer sees only their own row.
        var weeks = (await asha.GetFromJsonAsync<JsonElement>($"/api/workload?from={start:yyyy-MM-dd}&weeks=2&projectId={projectId}")).GetProperty("people");
        Assert.Equal(1, weeks.GetArrayLength());
        Assert.Equal(60m, weeks[0].GetProperty("cells").EnumerateArray().Sum(c => c.GetProperty("planned").GetDecimal()));
        var cell = await pm.GetFromJsonAsync<JsonElement[]>($"/api/workload/cell?userId={ashaId}&week={start:yyyy-MM-dd}");
        Assert.Equal("PL-1", Assert.Single(cell!).GetProperty("key").GetString());
    }

    [Fact]
    public async Task Someone_free_with_the_right_skill_is_suggested_with_a_reason()
    {
        var pm = await app.SignUpAsync("Sue Gest", "sue@w12.dev", "Suggest Co");
        var projectId = await TestApp.CreateProjectAsync(pm, "Suggest", "SG");
        await Ok(await pm.PutAsJsonAsync("/api/me/profile", new { name = "Sue Gest", title = "Lead", skills = new[] { "Angular" }, weeklyHours = 40 }));

        var options = await pm.GetFromJsonAsync<JsonElement[]>($"/api/projects/{projectId}/assignees?title=Login&labels=angular&hours=2&dueDate={NextMonday():yyyy-MM-dd}");

        Assert.Contains("h free · skill: Angular", Assert.Single(options!).GetProperty("reason").GetString());
    }

    [Fact]
    public async Task A_project_that_requires_points_does_not_start_a_sprint_with_an_unestimated_ticket()
    {
        var pm = await app.SignUpAsync("Poe Int", "poe@w12.dev", "Points Co");
        var projectId = await TestApp.CreateProjectAsync(pm, "Points", "PT");
        await Ok(await pm.PutAsJsonAsync($"/api/projects/{projectId}/estimation", new { estimates = "PointsAndHours", pointScale = "Fibonacci", requirePoints = true }));
        var sprintId = (await Json(await pm.PostAsJsonAsync($"/api/projects/{projectId}/sprints", new { }))).GetProperty("id").GetGuid();
        var ticketId = await TicketAsync(pm, projectId, new { type = "Task", title = "No points" });
        await Ok(await Patch(pm, ticketId, new { sprintId }));

        var refused = await pm.PostAsync($"/api/projects/{projectId}/sprints/{sprintId}/start", null);
        Assert.Equal(HttpStatusCode.Conflict, refused.StatusCode);
        Assert.Contains("PT-1", await refused.Content.ReadAsStringAsync());

        await Ok(await Patch(pm, ticketId, new { points = 3 }));
        await Ok(await pm.PostAsync($"/api/projects/{projectId}/sprints/{sprintId}/start", null));
    }

    [Fact]
    public async Task Import_checks_rows_first_creates_only_good_ones_and_undo_removes_only_those()
    {
        var pm = await app.SignUpAsync("Ivy Port", "ivy@w12.dev", "Import Co");
        var projectId = await TestApp.CreateProjectAsync(pm, "Import", "IM");
        var kept = await TicketAsync(pm, projectId, new { type = "Task", title = "Was here before" });
        const string csv = "Summary,Issue Type,Assignee,Due Date,Labels\r\n\"Fix, login\",Bug,ivy@w12.dev,2027-02-01,\"ui, auth\"\r\n,Task,,,\r\nSecond,Task,nobody@x.dev,,\r\nThird,Task,,03/04/2027,\r\n";

        var preview = await Json(await pm.PostAsJsonAsync($"/api/projects/{projectId}/imports/preview", new { csv }));
        Assert.Equal((4, 2), (preview.GetProperty("total").GetInt32(), preview.GetProperty("ready").GetInt32()));
        Assert.Equal([3, 5], preview.GetProperty("errors").EnumerateArray().Select(e => e.GetProperty("row").GetInt32()));
        Assert.Contains("nobody@x.dev", preview.GetProperty("warnings")[0].GetProperty("message").GetString());
        Assert.Equal(1, (await pm.GetFromJsonAsync<JsonElement>($"/api/projects/{projectId}/tickets")).GetArrayLength()); // dry run saved nothing

        var done = await Json(await pm.PostAsJsonAsync($"/api/projects/{projectId}/imports", new { csv, fileName = "jira.csv", mapping = preview.GetProperty("mapping") }));
        Assert.Equal(2, done.GetProperty("count").GetInt32());
        Assert.Equal(3, (await pm.GetFromJsonAsync<JsonElement>($"/api/projects/{projectId}/tickets")).GetArrayLength());
        var next = await TicketAsync(pm, projectId, new { type = "Task", title = "After" });

        var undo = await Json(await pm.PostAsync($"/api/projects/{projectId}/imports/{done.GetProperty("id").GetGuid()}/undo", null));
        Assert.Equal(2, undo.GetProperty("deleted").GetInt32());
        var left = (await pm.GetFromJsonAsync<JsonElement>($"/api/projects/{projectId}/tickets")).EnumerateArray().Select(t => t.GetProperty("id").GetGuid()).Order();
        Assert.Equal(new[] { kept, next }.Order(), left);
    }

    [Fact]
    public async Task Team_filter_narrows_the_dashboard_and_the_standup_page()
    {
        var pm = await app.SignUpAsync("Tia Team", "tia@w12.dev", "Team Co");
        var projectId = await TestApp.CreateProjectAsync(pm, "Teams", "TM");
        await TicketAsync(pm, projectId, new { type = "Task", title = "Nobody's" });
        var team = await Json(await pm.PostAsJsonAsync("/api/org/teams", new { name = "Empty", memberIds = Array.Empty<Guid>() }));
        var teamId = team.GetProperty("id").GetGuid();

        Assert.Equal(1, (await pm.GetFromJsonAsync<JsonElement>("/api/dashboard")).GetProperty("open").GetInt32());
        Assert.Equal(0, (await pm.GetFromJsonAsync<JsonElement>($"/api/dashboard?teamId={teamId}")).GetProperty("open").GetInt32());
        Assert.Equal(0, (await pm.GetFromJsonAsync<JsonElement>($"/api/projects/{projectId}/standup?teamId={teamId}")).GetProperty("missing").GetArrayLength());
    }

    /// <summary>A Monday at least a week ahead, so nothing of the sprint is in the past.</summary>
    private static DateOnly NextMonday()
    {
        var day = DateOnly.FromDateTime(DateTime.UtcNow).AddDays(7);
        return day.AddDays(((int)DayOfWeek.Monday - (int)day.DayOfWeek + 7) % 7);
    }

    private static async Task<Guid> TicketAsync(HttpClient c, Guid projectId, object body) =>
        (await Json(await c.PostAsJsonAsync($"/api/projects/{projectId}/tickets", body))).GetProperty("id").GetGuid();

    private static Task<HttpResponseMessage> Patch(HttpClient c, Guid ticketId, object body) => c.PatchAsJsonAsync($"/api/tickets/{ticketId}", body);

    private static async Task Ok(HttpResponseMessage res) => Assert.True(res.IsSuccessStatusCode, $"{res.RequestMessage?.RequestUri} → {(int)res.StatusCode} {await res.Content.ReadAsStringAsync()}");

    private static async Task<JsonElement> Json(HttpResponseMessage res)
    {
        await Ok(res);
        return await res.Content.ReadFromJsonAsync<JsonElement>();
    }
}
