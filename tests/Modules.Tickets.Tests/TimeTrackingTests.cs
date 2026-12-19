using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using TestSupport;

namespace Modules.Tickets.Tests;

/// <summary>Week 5 Task 4: light time tracking. The rest (timer reload in the browser, Developer 403 on others' entries) is in TEST-PLAN.md.</summary>
public sealed class TimeTrackingTests(TestApp app) : IClassFixture<TestApp>
{
    [Fact]
    public async Task Main_logging_1h_30m_shows_against_the_estimate_and_in_my_week()
    {
        var dev = await app.SignUpAsync("Tim Time", "tim@time.dev", "Time Co");
        var projectId = await TestApp.CreateProjectAsync(dev, "Timed", "TM");
        var ticketId = await TicketAsync(dev, projectId, hours: 8);
        var day = DateOnly.FromDateTime(DateTime.UtcNow.AddDays(-1));

        var res = await dev.PostAsJsonAsync($"/api/tickets/{ticketId}/time", new { minutes = 90, day, note = "API spike" });
        Assert.Equal(HttpStatusCode.Created, res.StatusCode);

        var time = await dev.GetFromJsonAsync<JsonElement>($"/api/tickets/{ticketId}/time");
        Assert.Equal(90, time.GetProperty("loggedMinutes").GetInt32());
        Assert.Equal(8, time.GetProperty("estimateHours").GetDecimal());
        Assert.True(Assert.Single(time.GetProperty("entries").EnumerateArray()).GetProperty("canEdit").GetBoolean());

        var week = await dev.GetFromJsonAsync<JsonElement[]>($"/api/time/week?start={day.AddDays(-2):yyyy-MM-dd}");
        Assert.Equal("TM-1", Assert.Single(week!).GetProperty("key").GetString());
    }

    [Fact]
    public async Task Edge_only_one_timer_runs_and_it_is_still_there_on_the_next_load()
    {
        var dev = await app.SignUpAsync("Ria Run", "ria@time.dev", "Timer Co");
        var projectId = await TestApp.CreateProjectAsync(dev, "Running", "RN");
        var first = await TicketAsync(dev, projectId);
        var second = await TicketAsync(dev, projectId);

        Assert.Equal(HttpStatusCode.NoContent, (await dev.PostAsync($"/api/tickets/{first}/timer", null)).StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, (await dev.PostAsync($"/api/tickets/{second}/timer", null)).StatusCode);

        var timer = await dev.GetFromJsonAsync<JsonElement>("/api/time/timer");
        Assert.Equal(first, timer.GetProperty("ticketId").GetGuid());
        var stopped = await (await dev.PostAsync("/api/time/timer/stop", null)).Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal(1, stopped.GetProperty("minutes").GetInt32()); // under a minute still counts as 1
        Assert.Equal(HttpStatusCode.NoContent, (await dev.GetAsync("/api/time/timer")).StatusCode);
    }

    private static async Task<Guid> TicketAsync(HttpClient client, Guid projectId, decimal? hours = null)
    {
        var res = await client.PostAsJsonAsync($"/api/projects/{projectId}/tickets", new { type = "Task", title = "Work", hours });
        return (await res.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("id").GetGuid();
    }
}
