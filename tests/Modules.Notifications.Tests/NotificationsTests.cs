using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Platform;
using TestSupport;

namespace Modules.Notifications.Tests;

public sealed class NotificationsTests(TestApp app) : IClassFixture<TestApp>
{
    [Fact]
    public async Task Mention_creates_one_notification_and_one_email()
    {
        var (pm, dev, devId, ticketId) = await SetUpAsync("m");
        var post = await pm.PostAsJsonAsync($"/api/tickets/{ticketId}/comments", new { body = "@Dana can you check?", mentions = new[] { devId, devId } });
        Assert.Equal(HttpStatusCode.Created, post.StatusCode);
        await app.DrainOutboxAsync();
        await app.DrainOutboxAsync(); // a replay must not duplicate

        var list = await dev.GetFromJsonAsync<JsonElement[]>("/api/notifications?filter=mentions");
        var n = Assert.Single(list!);
        Assert.Equal("NT-1", n.GetProperty("ticketKey").GetString());
        Assert.Equal("Pat Pm", n.GetProperty("actorName").GetString());
        Assert.Single(app.Emails.To("dana.m@notify.dev"), e => e.Subject.Contains("mentioned you on NT-1"));
        Assert.Equal(1, await UnreadAsync(dev));

        Assert.Equal(HttpStatusCode.NoContent, (await dev.PostAsync("/api/notifications/read-all", null)).StatusCode);
        Assert.Equal(0, await UnreadAsync(dev));
    }

    [Fact]
    public async Task Mention_of_a_non_member_is_ignored()
    {
        var (pm, _, _, ticketId) = await SetUpAsync("x");
        var outsider = await app.SignUpAsync("Olly Outsider", "olly@elsewhere.dev", "Elsewhere");
        var outsiderId = (await outsider.GetFromJsonAsync<JsonElement>("/api/auth/me")).GetProperty("userId").GetGuid();

        var post = await pm.PostAsJsonAsync($"/api/tickets/{ticketId}/comments", new { body = "@Olly look", mentions = new[] { outsiderId } });
        Assert.Equal(HttpStatusCode.Created, post.StatusCode);
        Assert.Empty((await post.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("mentions").EnumerateArray());
        await app.DrainOutboxAsync();

        Assert.Equal(0, await UnreadAsync(outsider));
        Assert.DoesNotContain(app.Emails.To("olly@elsewhere.dev"), e => e.Subject.Contains("mentioned"));
    }

    private async Task<(HttpClient Pm, HttpClient Dev, Guid DevId, Guid TicketId)> SetUpAsync(string tag)
    {
        var pm = await app.SignUpAsync("Pat Pm", $"pat.{tag}@notify.dev", $"Notify {tag}");
        var projectId = await TestApp.CreateProjectAsync(pm, "Notes", "NT");
        var dev = await app.InviteAndJoinAsync(pm, "Dana Dev", $"dana.{tag}@notify.dev", OrgRole.Member);
        await pm.PostAsJsonAsync($"/api/projects/{projectId}/members", new { email = $"dana.{tag}@notify.dev", role = "Developer" });
        var devId = (await dev.GetFromJsonAsync<JsonElement>("/api/auth/me")).GetProperty("userId").GetGuid();
        var res = await pm.PostAsJsonAsync($"/api/projects/{projectId}/tickets", new { type = "Task", title = "Ping" });
        return (pm, dev, devId, (await res.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("id").GetGuid());
    }

    private static async Task<int> UnreadAsync(HttpClient client) =>
        (await client.GetFromJsonAsync<JsonElement>("/api/notifications/unread-count")).GetProperty("count").GetInt32();
}
