using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Platform;
using TestSupport;

namespace Smoke.Security;

/// <summary>Week 12: deactivation ends access at once, mandatory two-factor blocks everything else, exports are formula-safe, and admin data stays with admins.</summary>
public sealed class Week12AccessTests(TestApp app) : IClassFixture<TestApp>
{
    [Fact]
    public async Task A_deactivated_persons_open_session_gets_401_on_the_next_request_and_history_keeps_their_name()
    {
        var owner = await app.SignUpAsync("Ola Owner", "ola@s12.dev", "Deact");
        var dan = await app.InviteAndJoinAsync(owner, "Dan Gone", "dan@s12.dev", OrgRole.Admin);
        var danId = await IdAsync(dan);
        var projectId = await TestApp.CreateProjectAsync(owner, "History", "HI");
        await owner.PostAsJsonAsync($"/api/projects/{projectId}/members", new { email = "dan@s12.dev", role = "Developer" });
        var ticket = await (await dan.PostAsJsonAsync($"/api/projects/{projectId}/tickets", new { type = "Task", title = "By Dan" })).Content.ReadFromJsonAsync<JsonElement>();
        await app.DrainOutboxAsync();
        Assert.Equal(HttpStatusCode.OK, (await dan.GetAsync("/api/my-day")).StatusCode);

        Assert.Equal(HttpStatusCode.NoContent, (await owner.PostAsJsonAsync($"/api/org/members/{danId}/deactivate", new { })).StatusCode);

        // The app has no API tokens: the session cookie is the only credential, and it is dead for every request type.
        Assert.Equal(HttpStatusCode.Unauthorized, (await dan.GetAsync("/api/my-day")).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await dan.PostAsJsonAsync("/api/todos", new { title = "x" })).StatusCode);
        var signIn = await app.Client().PostAsJsonAsync("/api/auth/signin", new { email = "dan@s12.dev", password = TestApp.Password, remember = true });
        Assert.Equal(HttpStatusCode.Forbidden, signIn.StatusCode);

        Assert.Contains("Dan Gone", await owner.GetStringAsync($"/api/tickets/{ticket.GetProperty("id").GetGuid()}/activity"));
        Assert.Contains("Dan Gone (deactivated)", await owner.GetStringAsync($"/api/people/{danId}") + await owner.GetStringAsync($"/api/projects/{projectId}/members"));
    }

    [Fact]
    public async Task Eight_days_after_two_factor_became_mandatory_a_user_without_it_reaches_only_the_setup()
    {
        var owner = await app.SignUpAsync("Mandy Rule", "mandy@s12.dev", "Must 2FA");
        var max = await app.InviteAndJoinAsync(owner, "Max Late", "max@s12.dev", OrgRole.Member);
        Assert.Equal(HttpStatusCode.NoContent, (await owner.PutAsJsonAsync("/api/org/two-factor", new { required = true })).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await max.GetAsync("/api/my-day")).StatusCode); // seven days of reminders

        app.Clock.Now = DateTimeOffset.UtcNow.AddDays(8);
        try
        {
            var client = app.Client();
            Assert.True((await client.PostAsJsonAsync("/api/auth/signin", new { email = "max@s12.dev", password = TestApp.Password, remember = true })).IsSuccessStatusCode);
            foreach (var url in new[] { "/api/my-day", "/api/projects", "/api/people", "/api/dashboard", "/api/me/time-off", "/api/me/export" })
            {
                var res = await client.GetAsync(url);
                Assert.True(res.StatusCode == HttpStatusCode.Forbidden, $"{url} → {(int)res.StatusCode}");
                Assert.Contains("two-factor-required", await res.Content.ReadAsStringAsync());
            }

            Assert.Equal(HttpStatusCode.OK, (await client.GetAsync("/api/auth/me")).StatusCode);
            var key = (await (await client.PostAsync("/api/me/two-factor/setup", null)).Content.ReadFromJsonAsync<JsonElement>()).GetProperty("key").GetString()!;
            Assert.Equal(HttpStatusCode.OK, (await client.PostAsJsonAsync("/api/me/two-factor/enable", new { code = Totp.Code(key) })).StatusCode);
            Assert.Equal(HttpStatusCode.OK, (await client.GetAsync("/api/my-day")).StatusCode);
        }
        finally
        {
            app.Clock.Now = null;
        }
    }

    [Fact]
    public async Task A_formula_in_a_ticket_title_is_exported_as_text()
    {
        var pm = await app.SignUpAsync("Fay Formula", "fay@s12.dev", "Formula");
        var projectId = await TestApp.CreateProjectAsync(pm, "Sheets", "SH");
        await pm.PostAsJsonAsync($"/api/projects/{projectId}/tickets", new { type = "Task", title = "=HYPERLINK(\"x\")" });

        var csv = await pm.GetStringAsync($"/api/projects/{projectId}/tickets/export.csv");

        Assert.Contains(",\"'=HYPERLINK(\"\"x\"\")\",", csv);
        Assert.DoesNotContain("\"=", csv);
    }

    [Fact]
    public async Task Members_cannot_open_any_admin_console_section()
    {
        var owner = await app.SignUpAsync("Ada Admin", "ada@s12.dev", "Console");
        var mel = await app.InviteAndJoinAsync(owner, "Mel Member", "mel@s12.dev", OrgRole.Member);
        var melId = await IdAsync(mel);
        string[] sections =
        [
            "/api/org/audit", "/api/org/audit/export.csv", "/api/org/email-queue", "/api/org/integrations", "/api/org/workflow-templates", "/api/org/members/all",
            $"/api/org/members/{melId}/handover",
        ];
        foreach (var url in sections)
        {
            Assert.True((await owner.GetAsync(url)).IsSuccessStatusCode, url);
            var res = await mel.GetAsync(url);
            Assert.True(res.StatusCode == HttpStatusCode.Forbidden, $"{url} → {(int)res.StatusCode}");
        }

        Assert.Equal(HttpStatusCode.Forbidden, (await mel.PutAsJsonAsync("/api/org/two-factor", new { required = true })).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await mel.PutAsJsonAsync("/api/org/settings", new { name = "Mine" })).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await mel.PostAsJsonAsync($"/api/org/members/{await IdAsync(owner)}/deactivate", new { })).StatusCode);
    }

    [Fact]
    public async Task A_manager_sees_the_dates_of_leave_but_never_the_reason_and_org_B_sees_nobody()
    {
        var owner = await app.SignUpAsync("Una Boss", "una@s12.dev", "Leave A");
        var rex = await app.InviteAndJoinAsync(owner, "Rex Report", "rex@s12.dev", OrgRole.Member);
        var rexId = await IdAsync(rex);
        var today = DateOnly.FromDateTime(DateTime.UtcNow);
        Assert.True((await rex.PostAsJsonAsync("/api/me/time-off", new { startDate = today, endDate = today.AddDays(2), reason = "Secret surgery" })).IsSuccessStatusCode);

        var seen = await owner.GetStringAsync($"/api/people/{rexId}") + await owner.GetStringAsync("/api/people") + await owner.GetStringAsync("/api/workload");
        Assert.Contains(today.ToString("yyyy-MM-dd"), seen);
        Assert.DoesNotContain("Secret surgery", seen);
        Assert.DoesNotContain("reason", seen, StringComparison.OrdinalIgnoreCase);

        var other = await app.SignUpAsync("Ben B", "ben@s12b.dev", "Leave B");
        Assert.Equal(HttpStatusCode.NotFound, (await other.GetAsync($"/api/people/{rexId}")).StatusCode);
        Assert.DoesNotContain("Rex", await other.GetStringAsync("/api/people") + await other.GetStringAsync("/api/org/members/all") + await other.GetStringAsync("/api/workload"));
    }

    private static async Task<Guid> IdAsync(HttpClient c) => (await c.GetFromJsonAsync<JsonElement>("/api/auth/me")).GetProperty("userId").GetGuid();
}
