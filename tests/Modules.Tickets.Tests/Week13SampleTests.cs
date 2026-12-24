using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Orgs.Infrastructure;
using Platform;
using TestSupport;
using Tickets.Infrastructure;

namespace Modules.Tickets.Tests;

/// <summary>Week 13 task 2: the sample project and the activation events (FR-13.2-13.4).</summary>
public sealed class Week13SampleTests(TestApp app) : IClassFixture<TestApp>
{
    [Fact]
    public async Task The_sample_takes_no_seat_works_on_day_one_and_disappears_completely()
    {
        var owner = await app.SignUpAsync("Sam Owner", "sam@w13s.dev", "Sample Co");
        for (var i = 2; i <= 9; i++)
        {
            await app.InviteAndJoinAsync(owner, $"User {i}", $"u{i}@w13s.dev", OrgRole.Member);
        }

        await app.DrainOutboxAsync();
        var orgId = (await owner.GetFromJsonAsync<JsonElement>("/api/auth/me")).GetProperty("orgId").GetGuid();
        var before = await RowsAsync(orgId);

        // The name Chrome reports in India; this PostgreSQL build does not know it.
        await owner.PutAsJsonAsync("/api/org/settings", new { name = "Sample Co", timeZone = "Asia/Calcutta", workingDays = new[] { 1, 2, 3, 4, 5 } });
        var id = await SampleAsync(owner);
        Assert.Equal(id, await SampleAsync(owner)); // a second click opens the same one

        // Day one: numbers, charts and a health score, clearly marked.
        var project = await owner.GetFromJsonAsync<JsonElement>($"/api/projects/{id}");
        Assert.True(project.GetProperty("isSample").GetBoolean());
        var dash = await owner.GetFromJsonAsync<JsonElement>("/api/dashboard");
        Assert.True(dash.GetProperty("open").GetInt32() > 10);
        Assert.Equal(3, dash.GetProperty("blocked").GetInt32());
        Assert.True((await owner.GetFromJsonAsync<JsonElement>($"/api/projects/{id}/health")).GetProperty("score").GetInt32() is > 0 and < 100);
        Assert.Equal(30, (await owner.GetFromJsonAsync<JsonElement[]>($"/api/projects/{id}/tickets"))!.Length);
        Assert.True((await owner.GetFromJsonAsync<JsonElement>("/api/insights/cycle")).GetProperty("dots").GetArrayLength() >= 14);
        Assert.Contains("(sample)", await owner.GetStringAsync($"/api/projects/{id}/feed"));

        // Nobody is told about demo data, however long it stays blocked.
        foreach (var job in app.Services.GetServices<IHourlyJob>())
        {
            await job.RunAsync(DateTimeOffset.UtcNow.AddDays(20), default);
        }

        await app.DrainOutboxAsync();
        Assert.Empty((await owner.GetFromJsonAsync<JsonElement[]>("/api/notifications"))!);

        // Nine people and a sample: the tenth person still fits, the eleventh does not.
        await app.InviteAndJoinAsync(owner, "User 10", "u10@w13s.dev", OrgRole.Member);
        Assert.Equal(HttpStatusCode.Conflict, (await owner.PostAsJsonAsync("/api/org/invites", new { email = "u11@w13s.dev", role = "Member" })).StatusCode);

        // With a real project, org-wide numbers leave the sample out; its own dashboard stays.
        var real = await TestApp.CreateProjectAsync(owner, "Real work", "RW");
        await app.DrainOutboxAsync();
        Assert.Equal(0, (await owner.GetFromJsonAsync<JsonElement>("/api/dashboard")).GetProperty("open").GetInt32());
        Assert.True((await owner.GetFromJsonAsync<JsonElement>($"/api/dashboard?scope=Project&projectId={id}")).GetProperty("open").GetInt32() > 10);

        Assert.Equal(HttpStatusCode.Conflict, (await owner.DeleteAsync($"/api/projects/{real}/sample")).StatusCode);
        var withReal = await RowsAsync(orgId, exceptProject: id);
        Assert.Equal(HttpStatusCode.NoContent, (await owner.DeleteAsync($"/api/projects/{id}/sample")).StatusCode);
        await app.DrainOutboxAsync();
        Assert.Equal(HttpStatusCode.NotFound, (await owner.GetAsync($"/api/projects/{id}")).StatusCode);
        var after = await RowsAsync(orgId);
        Assert.DoesNotContain(after, t => t.Key.StartsWith("tickets.", StringComparison.Ordinal) && t.Value > before.GetValueOrDefault(t.Key) && t.Key is not ("tickets.flow_days" or "tickets.git_automation"));
        string[] Kept(Dictionary<string, long> rows) => [.. rows.Where(r => r.Key.StartsWith("projects.", StringComparison.Ordinal) || r.Key is "tickets.flow_days" or "tickets.git_automation").Select(r => $"{r.Key} {r.Value}").Order()];
        Assert.Equal(Kept(withReal), Kept(after)); // what is left belongs to the real project
    }

    [Fact]
    public async Task Activation_events_count_orgs_once_without_naming_them_and_only_the_operator_sees_the_funnel()
    {
        var owner = await app.SignUpAsync("Ada Funnel", "ada@w13f.dev", "Funnel Co");
        await SampleAsync(owner);
        await app.DrainOutboxAsync();
        async Task<string[]> Events() => [.. (await owner.GetFromJsonAsync<JsonElement>("/api/org/setup")).GetProperty("events").EnumerateArray().Select(e => e.GetString()!).Order()];
        Assert.Equal(["signup_completed"], await Events()); // the sample is not a first project or ticket

        await owner.PutAsJsonAsync("/api/org/settings", new { name = "Funnel Co", timeZone = "Europe/Berlin", workingDays = new[] { 1, 2, 3, 4 } });
        await app.InviteAndJoinAsync(owner, "Ben Funnel", "ben@w13f.dev", OrgRole.Member);
        var project = await TestApp.CreateProjectAsync(owner, "First", "FI");
        await owner.PostAsJsonAsync($"/api/projects/{project}/tickets", new { type = "Task", title = "One" });
        await owner.PostAsJsonAsync($"/api/projects/{project}/tickets", new { type = "Task", title = "Two" });
        await app.DrainOutboxAsync();
        Assert.Equal(["first_project_created", "first_teammate_joined", "first_ticket_created", "invite_sent", "org_named", "signup_completed"], await Events());

        Assert.True((await owner.GetFromJsonAsync<JsonElement>("/api/auth/me")).GetProperty("setupOpen").GetBoolean());
        Assert.Equal(HttpStatusCode.NoContent, (await owner.PostAsync("/api/org/setup/close", null)).StatusCode);
        Assert.False((await owner.GetFromJsonAsync<JsonElement>("/api/auth/me")).GetProperty("setupOpen").GetBoolean());

        Assert.Equal(HttpStatusCode.NotFound, (await owner.GetAsync("/api/admin/activation")).StatusCode);
        var op = await app.SignUpAsync("Olga Operator", TestApp.OperatorEmail, "Ops");
        var funnel = await op.GetStringAsync("/api/admin/activation");
        Assert.Contains("\"first_ticket_created\"", funnel);
        Assert.DoesNotContain("Funnel Co", funnel);

        await using var scope = app.Services.CreateAsyncScope();
        var orgs = scope.ServiceProvider.GetRequiredService<OrgsDbContext>();
        var orgId = (await owner.GetFromJsonAsync<JsonElement>("/api/auth/me")).GetProperty("orgId").GetGuid();
        Assert.False(await orgs.Activation.AnyAsync(a => a.OrgKey.Contains(orgId.ToString("N")) || a.OrgKey.Contains(orgId.ToString())));
    }

    private static async Task<Guid> SampleAsync(HttpClient client)
    {
        var res = await client.PostAsync("/api/projects/sample", null);
        Assert.True(res.IsSuccessStatusCode, await res.Content.ReadAsStringAsync());
        return (await res.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("id").GetGuid();
    }

    /// <summary>Rows of one org in every tenant table of the projects and tickets schemas.</summary>
    private async Task<Dictionary<string, long>> RowsAsync(Guid orgId, Guid? exceptProject = null)
    {
        await using var scope = app.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<TicketsDbContext>().Database;
        var tables = await db.SqlQueryRaw<string>(
            "SELECT o.table_schema || '.' || o.table_name || CASE WHEN p.column_name IS NULL THEN '' ELSE '*' END AS \"Value\" FROM information_schema.columns o LEFT JOIN information_schema.columns p ON p.table_schema = o.table_schema AND p.table_name = o.table_name AND p.column_name = 'project_id' WHERE o.column_name = 'org_id' AND o.table_schema IN ('projects', 'tickets') AND o.table_name NOT LIKE 'outbox%'").ToListAsync();
        Assert.True(tables.Count > 25);
        var rows = new Dictionary<string, long>();
        foreach (var t in tables)
        {
            var (name, own) = (t.TrimEnd('*'), t.EndsWith('*') || t == "projects.projects");
            var column = t == "projects.projects" ? "id" : "project_id";
            var sql = $"SELECT count(*) AS \"Value\" FROM {name} WHERE org_id = '{orgId}'" + (exceptProject is { } x && own ? $" AND {column} <> '{x}'" : "");
#pragma warning disable EF1002 // table names come from the database itself, ids are Guids
            rows[name] = await db.SqlQueryRaw<long>(sql).SingleAsync();
#pragma warning restore EF1002
        }

        return rows;
    }
}
