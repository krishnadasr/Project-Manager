using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Platform;
using TestSupport;

namespace Smoke.Security;

/// <summary>Milestone 1 "must for beta" checks: cross-org reads on the new cross-project endpoints, CSRF, per-ticket move rights.</summary>
public sealed class BetaGateTests(TestApp app) : IClassFixture<TestApp>
{
    [Fact]
    public async Task My_day_pulse_and_dashboard_never_show_another_orgs_tickets()
    {
        var a = await app.SignUpAsync("Ada A", "ada@ga.dev", "Gate A");
        var b = await app.SignUpAsync("Ben B", "ben@gb.dev", "Gate B");
        var bMe = (await b.GetFromJsonAsync<JsonElement>("/api/auth/me")).GetProperty("userId").GetGuid();
        var bProject = await TestApp.CreateProjectAsync(b, "B work", "BW");
        var today = DateOnly.FromDateTime(DateTime.UtcNow);
        var t = await b.PostAsJsonAsync($"/api/projects/{bProject}/tickets", new { type = "Task", title = "B only", assigneeUserId = bMe, dueDate = today });
        var id = (await t.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("id").GetGuid();
        await b.PatchAsJsonAsync($"/api/tickets/{id}", new { blockedReason = "B secret" });

        var pulse = await a.GetFromJsonAsync<JsonElement>($"/api/pulse?today={today:yyyy-MM-dd}");
        Assert.Equal((0, 0), (pulse.GetProperty("blocked").GetInt32(), pulse.GetProperty("dueToday").GetInt32()));
        var dash = await a.GetFromJsonAsync<JsonElement>("/api/dashboard");
        Assert.Equal((0, 0, 0), (dash.GetProperty("projects").GetInt32(), dash.GetProperty("open").GetInt32(), dash.GetProperty("activity").GetArrayLength()));
        Assert.DoesNotContain("B secret", await a.GetStringAsync("/api/my-day"));
        Assert.Equal(HttpStatusCode.NotFound, (await a.GetAsync($"/api/dashboard?scope=Project&projectId={bProject}")).StatusCode);
        Assert.Equal(1, (await b.GetFromJsonAsync<JsonElement>($"/api/pulse?today={today:yyyy-MM-dd}")).GetProperty("blocked").GetInt32());
    }

    [Fact]
    public async Task State_change_without_the_csrf_header_is_rejected()
    {
        var owner = await app.SignUpAsync("Cy Csrf", "cy@csrf.dev", "Csrf Co");
        owner.DefaultRequestHeaders.Remove("X-Requested-With");

        var res = await owner.PostAsJsonAsync("/api/projects", new { template = "Scrum", name = "Nope", key = "NOPE", sprintLengthWeeks = 2, estimates = "Points", visibility = "Org", people = Array.Empty<object>() });

        Assert.Equal(HttpStatusCode.BadRequest, res.StatusCode);
        owner.DefaultRequestHeaders.Add("X-Requested-With", "XMLHttpRequest");
        Assert.DoesNotContain(await owner.GetFromJsonAsync<JsonElement[]>("/api/projects") ?? [], p => p.GetProperty("key").GetString() == "NOPE");
    }

    [Fact]
    public async Task Developer_moves_only_their_own_tickets()
    {
        var pm = await app.SignUpAsync("Pam Pm", "pam@move.dev", "Move Co");
        var projectId = await TestApp.CreateProjectAsync(pm, "App", "APP");
        var dev = await app.InviteAndJoinAsync(pm, "Dev Dee", "dee@move.dev", OrgRole.Member);
        await pm.PostAsJsonAsync($"/api/projects/{projectId}/members", new { email = "dee@move.dev", role = "Developer" });
        var devId = (await dev.GetFromJsonAsync<JsonElement>("/api/auth/me")).GetProperty("userId").GetGuid();
        var statuses = (await pm.GetFromJsonAsync<JsonElement>($"/api/projects/{projectId}")).GetProperty("statuses").EnumerateArray()
            .ToDictionary(s => s.GetProperty("name").GetString()!, s => s.GetProperty("id").GetGuid());
        async Task<Guid> Create(Guid? assignee) =>
            (await (await pm.PostAsJsonAsync($"/api/projects/{projectId}/tickets", new { type = "Task", title = "T", assigneeUserId = assignee }))
                .Content.ReadFromJsonAsync<JsonElement>()).GetProperty("id").GetGuid();
        var mine = await Create(devId);
        var theirs = await Create(null);

        Assert.Equal(HttpStatusCode.NoContent, (await dev.PatchAsJsonAsync($"/api/tickets/{mine}", new { statusId = statuses["In progress"] })).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await dev.PatchAsJsonAsync($"/api/tickets/{theirs}", new { statusId = statuses["In progress"] })).StatusCode);
    }

    [Fact]
    public async Task Api_sends_security_headers_and_a_secure_cookie_behind_the_https_proxy()
    {
        await app.SignUpAsync("Hal Https", "hal@https.dev", "Https Co");
        var client = app.CreateClient(new() { HandleCookies = false });
        client.DefaultRequestHeaders.Add("X-Requested-With", "XMLHttpRequest");
        client.DefaultRequestHeaders.Add("X-Forwarded-Proto", "https");

        var res = await client.PostAsJsonAsync("/api/auth/signin", new { email = "hal@https.dev", password = TestApp.Password });

        Assert.Equal(HttpStatusCode.NoContent, res.StatusCode);
        var cookie = Assert.Single(res.Headers.GetValues("Set-Cookie"), c => c.StartsWith("pm.auth="));
        Assert.Contains("secure", cookie, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("httponly", cookie, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("samesite=lax", cookie, StringComparison.OrdinalIgnoreCase);
        Assert.Equal("nosniff", res.Headers.GetValues("X-Content-Type-Options").Single());
        Assert.Equal("DENY", res.Headers.GetValues("X-Frame-Options").Single());
        Assert.False(res.Headers.Contains("Server"));
    }
}
