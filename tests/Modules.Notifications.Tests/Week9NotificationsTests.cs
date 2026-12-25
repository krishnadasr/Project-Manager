using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.RegularExpressions;
using Microsoft.Extensions.DependencyInjection;
using Notifications.Infrastructure;
using Platform;
using TestSupport;

namespace Modules.Notifications.Tests;

/// <summary>Week 9 FR-10: daily digest (required edge case), preferences, unsubscribe links, one notification per user, batching.</summary>
public sealed class Week9NotificationsTests(TestApp app) : IClassFixture<TestApp>
{
    [Fact]
    public async Task First_settings_saved_from_several_tabs_at_once_all_succeed()
    {
        var user = await app.SignUpAsync("Tia Tabs", "tia@notify.dev");
        var saves = await Task.WhenAll(Enumerable.Range(0, 8).Select(_ => user.PutAsJsonAsync("/api/me/time-zone", new { timeZone = "Asia/Kolkata", auto = true })));
        Assert.All(saves, r => Assert.Equal(HttpStatusCode.NoContent, r.StatusCode));
    }

    [Fact]
    public async Task Digest_edge_Kolkata_user_gets_exactly_one_digest_after_08_IST_and_none_without_events()
    {
        var (pm, dev, devId, projectId) = await SetUpAsync("dg");
        Assert.Equal(HttpStatusCode.NoContent, (await dev.PutAsJsonAsync("/api/me/time-zone", new { timeZone = "Asia/Kolkata" })).StatusCode);
        var prefs = await dev.GetFromJsonAsync<JsonElement>("/api/me/notifications");
        var enabled = On(prefs).Where(e => e != "Assigned.Email").Append("Assigned.Digest").ToArray();
        Assert.Equal(HttpStatusCode.OK, (await dev.PutAsJsonAsync("/api/me/notifications", new { enabled, workingDays = new[] { 1, 2, 3, 4, 5 }, standupAt = "17:30" })).StatusCode);
        await pm.PostAsJsonAsync($"/api/projects/{projectId}/tickets", new { type = "Task", title = "Digest me", assigneeUserId = devId });
        await app.DrainOutboxAsync();
        Assert.DoesNotContain(app.Emails.To("dana.dg@notify.dev"), e => e.Subject.Contains("assigned you"));

        // Next Monday to Friday at least two days ahead, hourly ticks from 00:00 UTC (05:30 IST).
        var day = DateOnly.FromDateTime(DateTime.UtcNow).AddDays(2);
        while (day.DayOfWeek is DayOfWeek.Saturday or DayOfWeek.Sunday)
        {
            day = day.AddDays(1);
        }

        var first = (int?)null;
        for (var hour = 0; hour < 24; hour++)
        {
            await DigestAsync(new DateTimeOffset(day.ToDateTime(new TimeOnly(hour, 0)), TimeSpan.Zero));
            first ??= Digests().Count == 1 ? hour : null;
        }

        Assert.Single(Digests());
        Assert.Equal(3, first); // 02:00 UTC = 07:30 IST: not yet; 03:00 UTC = 08:30 IST: sent
        Assert.Contains("Digest me", Digests()[0].Body);

        // Next working day with nothing new: no email.
        var next = day.AddDays(day.DayOfWeek == DayOfWeek.Friday ? 3 : 1);
        for (var hour = 0; hour < 24; hour++)
        {
            await DigestAsync(new DateTimeOffset(next.ToDateTime(new TimeOnly(hour, 0)), TimeSpan.Zero));
        }

        Assert.Single(Digests());
    }

    [Fact]
    public async Task Watcher_who_is_also_assignee_gets_one_status_notification_and_six_updates_fold_into_one()
    {
        var (pm, dev, devId, projectId) = await SetUpAsync("fold");
        var res = await pm.PostAsJsonAsync($"/api/projects/{projectId}/tickets", new { type = "Task", title = "Busy", assigneeUserId = devId });
        var id = (await res.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("id").GetGuid();
        var statuses = (await pm.GetFromJsonAsync<JsonElement>($"/api/projects/{projectId}")).GetProperty("statuses").EnumerateArray().Select(s => s.GetProperty("id").GetGuid()).ToList();

        await pm.PatchAsJsonAsync($"/api/tickets/{id}", new { statusId = statuses[2] });
        await app.DrainOutboxAsync();
        var bell = await dev.GetFromJsonAsync<JsonElement[]>("/api/notifications");
        Assert.Single(bell!, n => n.GetProperty("kind").GetString() == "StatusChanged"); // dev watches (auto) and is the assignee: still one

        // Assigned + 5 status changes = 6 events on one ticket within 10 minutes → one item.
        foreach (var s in statuses.Skip(3).Take(4))
        {
            await pm.PatchAsJsonAsync($"/api/tickets/{id}", new { statusId = s });
        }

        await app.DrainOutboxAsync();
        var folded = Assert.Single((await dev.GetFromJsonAsync<JsonElement[]>("/api/notifications"))!);
        Assert.Equal("Updates", folded.GetProperty("kind").GetString());
        Assert.Equal("6 updates on NT-1", folded.GetProperty("text").GetString());
    }

    [Fact]
    public async Task Unsubscribe_link_turns_off_that_one_email_without_sign_in_and_a_forged_link_is_rejected()
    {
        var (pm, dev, devId, projectId) = await SetUpAsync("un");
        await pm.PostAsJsonAsync($"/api/projects/{projectId}/tickets", new { type = "Task", title = "Mail me", assigneeUserId = devId });
        await app.DrainOutboxAsync();
        var mail = Assert.Single(app.Emails.To("dana.un@notify.dev"), e => e.Subject.Contains("assigned you NT-1"));
        var token = Uri.UnescapeDataString(Regex.Match(mail.Body, @"unsubscribe\?token=(\S+)").Groups[1].Value);

        var anonymous = app.Client();
        Assert.Equal(HttpStatusCode.BadRequest, (await anonymous.PostAsJsonAsync("/api/public/unsubscribe", new { token = token[..^2] + "xx" })).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await anonymous.PostAsJsonAsync("/api/public/unsubscribe", new { token })).StatusCode);

        var on = On(await dev.GetFromJsonAsync<JsonElement>("/api/me/notifications"));
        Assert.DoesNotContain("Assigned.Email", on);
        Assert.Contains("Mention.Email", on);
        Assert.Equal(HttpStatusCode.BadRequest, (await dev.PutAsJsonAsync("/api/me/notifications", new { enabled = new[] { "Nope.Email" }, workingDays = new[] { 1 } })).StatusCode);
    }

    private IReadOnlyList<(string To, string Subject, string Body)> Digests() =>
        [.. app.Emails.To("dana.dg@notify.dev").Where(e => e.Subject.StartsWith("Your daily digest", StringComparison.Ordinal))];

    private async Task DigestAsync(DateTimeOffset now)
    {
        foreach (var job in app.Services.GetServices<IHourlyJob>().OfType<DigestJob>())
        {
            await job.RunAsync(now, default);
        }
    }

    private static string[] On(JsonElement prefs) =>
        [.. prefs.GetProperty("kinds").EnumerateArray().SelectMany(k => k.GetProperty("on").EnumerateArray().Select(c => $"{k.GetProperty("kind").GetString()}.{c.GetString()}"))];

    private async Task<(HttpClient Pm, HttpClient Dev, Guid DevId, Guid ProjectId)> SetUpAsync(string tag)
    {
        var pm = await app.SignUpAsync("Pat Pm", $"pat.{tag}@notify.dev", $"Notify {tag}");
        var projectId = await TestApp.CreateProjectAsync(pm, "Notes", "NT");
        var dev = await app.InviteAndJoinAsync(pm, "Dana Dev", $"dana.{tag}@notify.dev", OrgRole.Member);
        await pm.PostAsJsonAsync($"/api/projects/{projectId}/members", new { email = $"dana.{tag}@notify.dev", role = "Developer" });
        var devId = (await dev.GetFromJsonAsync<JsonElement>("/api/auth/me")).GetProperty("userId").GetGuid();
        return (pm, dev, devId, projectId);
    }
}
