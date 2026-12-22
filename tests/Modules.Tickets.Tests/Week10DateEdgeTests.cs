using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using TestSupport;

namespace Modules.Tickets.Tests;

/// <summary>Week 10 required test (date bug, edge): from 18:30 UTC a project in Asia/Kolkata is already on the next calendar day.</summary>
public sealed class Week10DateEdgeTests(TestApp app) : IClassFixture<TestApp>
{
    [Theory]
    [InlineData(19, 0)]
    [InlineData(23, 59)]
    public async Task At_late_UTC_hours_today_is_the_next_IST_day_and_sprint_and_time_work(int hour, int minute)
    {
        var tag = $"d{hour}{minute}";
        var pm = await app.SignUpAsync("Ira Ist", $"ira@{tag}.dt.dev", $"Ist {tag}");
        var projectId = await TestApp.CreateProjectAsync(pm, "Late", tag.ToUpperInvariant());
        var ticket = await CreateAsync(pm, projectId, "Login", 5);
        var other = await CreateAsync(pm, projectId, "Logout", 3);
        var utcDay = DateOnly.FromDateTime(DateTime.UtcNow);
        app.Clock.Now = new DateTimeOffset(utcDay.ToDateTime(new TimeOnly(hour, minute)), TimeSpan.Zero);
        try
        {
            var ist = utcDay.AddDays(1); // 19:00 / 23:59 UTC = 00:30 / 05:29 IST next day

            // Sprint: starts on the IST day; today's burndown snapshot lands on day 1, not on the UTC "yesterday".
            var sprintId = (await (await pm.PostAsJsonAsync($"/api/projects/{projectId}/sprints", new { startDate = ist, endDate = ist.AddDays(13) }))
                .Content.ReadFromJsonAsync<JsonElement>()).GetProperty("id").GetGuid();
            foreach (var t in new[] { ticket, other })
            {
                Assert.Equal(HttpStatusCode.NoContent, (await pm.PatchAsJsonAsync($"/api/tickets/{t}", new { sprintId })).StatusCode);
            }

            Assert.Equal(HttpStatusCode.NoContent, (await pm.PostAsync($"/api/projects/{projectId}/sprints/{sprintId}/start", null)).StatusCode);
            var done = (await pm.GetFromJsonAsync<JsonElement>($"/api/projects/{projectId}")).GetProperty("statuses").EnumerateArray().Last().GetProperty("id").GetGuid();
            Assert.Equal(HttpStatusCode.NoContent, (await pm.PatchAsJsonAsync($"/api/tickets/{ticket}", new { statusId = done })).StatusCode);
            await app.DrainOutboxAsync();
            var days = (await pm.GetFromJsonAsync<JsonElement>($"/api/projects/{projectId}/sprints/active")).GetProperty("days").EnumerateArray().ToList();
            Assert.Equal(ist, DateOnly.Parse(days[0].GetProperty("date").GetString()!));
            Assert.Equal(3m, days[0].GetProperty("actual").GetDecimal());
            Assert.Equal(JsonValueKind.Null, days[1].GetProperty("actual").ValueKind);

            // Time: the IST day is "today"; two days ahead of it is rejected.
            Assert.Equal(HttpStatusCode.Created, (await Log(pm, ticket, 30, ist)).StatusCode);
            Assert.Equal(HttpStatusCode.BadRequest, (await Log(pm, ticket, 30, ist.AddDays(2))).StatusCode);

            // No browser date: the team standup page defaults to the project's day.
            var standup = await pm.GetFromJsonAsync<JsonElement>($"/api/projects/{projectId}/standup");
            Assert.Equal(ist, DateOnly.Parse(standup.GetProperty("day").GetString()!));
        }
        finally
        {
            app.Clock.Now = null;
        }
    }

    private static async Task<Guid> CreateAsync(HttpClient client, Guid projectId, string title, decimal points)
    {
        var res = await client.PostAsJsonAsync($"/api/projects/{projectId}/tickets", new { type = "Task", title, points });
        Assert.Equal(HttpStatusCode.Created, res.StatusCode);
        return (await res.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("id").GetGuid();
    }

    private static Task<HttpResponseMessage> Log(HttpClient client, Guid ticketId, int minutes, DateOnly day) =>
        client.PostAsJsonAsync($"/api/tickets/{ticketId}/time", new { minutes, day, note = "x" });
}
