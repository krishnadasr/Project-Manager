using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Platform;
using Tickets.Infrastructure;
using TestSupport;

namespace Modules.Tickets.Tests;

/// <summary>Milestone 2: the deferred Week 5 time-tracking cases from TEST-PLAN.md.</summary>
public sealed class TimeBacklogTests(TestApp app) : IClassFixture<TestApp>
{
    [Fact]
    public async Task Durations_of_1_minute_and_24_h_are_kept_and_0_or_24_h_plus_1_are_400()
    {
        var (pm, _, ticketId) = await SetupAsync("lim");
        var day = app.Clock.TodayIn("Asia/Kolkata"); // the project's day, not the UTC date

        Assert.Equal(HttpStatusCode.Created, (await Log(pm, ticketId, 1, day)).StatusCode);
        Assert.Equal(HttpStatusCode.Created, (await Log(pm, ticketId, 1440, day)).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await Log(pm, ticketId, 0, day)).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await Log(pm, ticketId, 1441, day)).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await Log(pm, ticketId, 30, day.AddDays(2))).StatusCode);
    }

    [Fact]
    public async Task A_timer_stopped_after_more_than_24_h_logs_24_h()
    {
        var (pm, _, ticketId) = await SetupAsync("day");
        await pm.PostAsync($"/api/tickets/{ticketId}/timer", null);
        await using (var scope = app.Services.CreateAsyncScope())
        {
            await scope.ServiceProvider.GetRequiredService<TicketsDbContext>().Timers.IgnoreQueryFilters().Where(t => t.TicketId == ticketId)
                .ExecuteUpdateAsync(s => s.SetProperty(t => t.StartedAt, DateTimeOffset.UtcNow.AddHours(-30)));
        }

        var stopped = await (await pm.PostAsync("/api/time/timer/stop", null)).Content.ReadFromJsonAsync<JsonElement>();

        Assert.Equal(1440, stopped.GetProperty("minutes").GetInt32());
    }

    [Fact]
    public async Task A_Developer_gets_403_on_another_person_entry_and_the_PM_can_edit_it()
    {
        var (pm, projectId, ticketId) = await SetupAsync("own");
        var dev = await app.InviteAndJoinAsync(pm, "Dev Time", "dev@own.tb.dev", OrgRole.Member);
        await pm.PostAsJsonAsync($"/api/projects/{projectId}/members", new { email = "dev@own.tb.dev", role = "Developer" });
        var day = app.Clock.TodayIn("Asia/Kolkata"); // the project's day, not the UTC date
        var devEntry = (await (await Log(dev, ticketId, 30, day)).Content.ReadFromJsonAsync<JsonElement>()).GetProperty("id").GetGuid();
        var pmEntry = (await (await Log(pm, ticketId, 30, day)).Content.ReadFromJsonAsync<JsonElement>()).GetProperty("id").GetGuid();

        Assert.Equal(HttpStatusCode.Forbidden, (await dev.PutAsJsonAsync($"/api/time/{pmEntry}", new { minutes = 60, day })).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await dev.DeleteAsync($"/api/time/{pmEntry}")).StatusCode);
        Assert.True((await pm.PutAsJsonAsync($"/api/time/{devEntry}", new { minutes = 45, day })).IsSuccessStatusCode);
        var time = await pm.GetFromJsonAsync<JsonElement>($"/api/tickets/{ticketId}/time");
        Assert.Equal(75, time.GetProperty("loggedMinutes").GetInt32());
    }

    [Fact]
    public async Task Timesheet_week_starts_on_the_given_Monday_and_shows_only_my_entries()
    {
        var (pm, projectId, ticketId) = await SetupAsync("wk");
        var dev = await app.InviteAndJoinAsync(pm, "Dev Week", "dev@wk.tb.dev", OrgRole.Member);
        await pm.PostAsJsonAsync($"/api/projects/{projectId}/members", new { email = "dev@wk.tb.dev", role = "Developer" });
        var today = app.Clock.TodayIn("Asia/Kolkata"); // the project's day, not the UTC date
        var monday = today.AddDays(-(((int)today.DayOfWeek + 6) % 7));
        await Log(pm, ticketId, 30, monday);
        await Log(pm, ticketId, 20, monday.AddDays(-1)); // Sunday of the week before
        await Log(dev, ticketId, 40, monday);

        var week = await pm.GetFromJsonAsync<JsonElement[]>($"/api/time/week?start={monday:yyyy-MM-dd}");

        Assert.Equal([30], week!.Select(e => e.GetProperty("minutes").GetInt32()));
    }

    private async Task<(HttpClient Pm, Guid ProjectId, Guid TicketId)> SetupAsync(string tag)
    {
        var pm = await app.SignUpAsync("Tia Time", $"tia@{tag}.tb.dev", $"Time {tag}");
        var projectId = await TestApp.CreateProjectAsync(pm, "Timed", tag.ToUpperInvariant());
        var res = await pm.PostAsJsonAsync($"/api/projects/{projectId}/tickets", new { type = "Task", title = "Work" });
        return (pm, projectId, (await res.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("id").GetGuid());
    }

    private static Task<HttpResponseMessage> Log(HttpClient client, Guid ticketId, int minutes, DateOnly day) =>
        client.PostAsJsonAsync($"/api/tickets/{ticketId}/time", new { minutes, day, note = "x" });
}
