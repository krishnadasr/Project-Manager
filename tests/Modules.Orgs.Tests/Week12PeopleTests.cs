using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Orgs.Infrastructure;
using Platform;
using TestSupport;

namespace Modules.Orgs.Tests;

/// <summary>Week 12: teams, deactivation with hand-over, and the append-only audit log.</summary>
public sealed class Week12PeopleTests(TestApp app) : IClassFixture<TestApp>
{
    [Fact]
    public async Task Deactivating_hands_open_tickets_and_the_manager_role_to_the_person_picked_and_can_be_reversed()
    {
        var owner = await app.SignUpAsync("Olga Owner", "olga@w12.dev", "People Co");
        var lee = await app.InviteAndJoinAsync(owner, "Lee Leaver", "lee@w12.dev", OrgRole.Admin);
        var (ownerId, leeId) = (await IdAsync(owner), await IdAsync(lee));
        var projectId = await TestApp.CreateProjectAsync(lee, "Handover", "HO"); // Lee is its only Project Manager
        await Ok(await owner.PostAsJsonAsync($"/api/projects/{projectId}/members", new { email = "olga@w12.dev", role = "Developer" }));
        var ticket = await Json(await lee.PostAsJsonAsync($"/api/projects/{projectId}/tickets", new { type = "Task", title = "Half done", assigneeUserId = leeId }));

        var seat = (await owner.GetFromJsonAsync<JsonElement[]>($"/api/org/members/{leeId}/handover"))!.Single();
        Assert.Equal((true, 1), (seat.GetProperty("onlyManager").GetBoolean(), seat.GetProperty("openTickets").GetInt32()));
        var refused = await owner.PostAsJsonAsync($"/api/org/members/{leeId}/deactivate", new { });
        Assert.Equal(HttpStatusCode.BadRequest, refused.StatusCode); // a project never loses its last manager

        await Ok(await owner.PostAsJsonAsync($"/api/org/members/{leeId}/deactivate", new { handOvers = new[] { new { projectId, toUserId = ownerId } } }));
        var moved = await owner.GetFromJsonAsync<JsonElement>($"/api/tickets/{ticket.GetProperty("key").GetString()}");
        Assert.Equal(ownerId, moved.GetProperty("assigneeUserId").GetGuid());
        var seats = await owner.GetFromJsonAsync<JsonElement[]>($"/api/projects/{projectId}/members");
        Assert.Equal("ProjectManager", seats!.Single(m => m.GetProperty("email").GetString() == "olga@w12.dev").GetProperty("role").GetString());

        await Ok(await owner.PostAsync($"/api/org/members/{leeId}/reactivate", null));
        var back = app.Client();
        Assert.True((await back.PostAsJsonAsync("/api/auth/signin", new { email = "lee@w12.dev", password = TestApp.Password, remember = true })).IsSuccessStatusCode);
        Assert.Equal(HttpStatusCode.OK, (await back.GetAsync("/api/auth/me")).StatusCode);
    }

    [Fact]
    public async Task A_whole_team_joins_a_project_in_one_step()
    {
        var owner = await app.SignUpAsync("Tess Teams", "tess@w12.dev", "Teams Co");
        var ann = await app.InviteAndJoinAsync(owner, "Ann A", "ann@w12.dev", OrgRole.Member);
        var bob = await app.InviteAndJoinAsync(owner, "Bob B", "bob@w12.dev", OrgRole.Member);
        var team = await Json(await owner.PostAsJsonAsync("/api/org/teams", new { name = "Web", leadUserId = await IdAsync(ann), memberIds = new[] { await IdAsync(ann), await IdAsync(bob) } }));
        var projectId = await TestApp.CreateProjectAsync(owner, "Joined", "JN");

        var res = await Json(await owner.PostAsJsonAsync($"/api/projects/{projectId}/members/team", new { teamId = team.GetProperty("id").GetGuid(), role = "Developer" }));

        Assert.Equal(2, res.GetProperty("added").GetInt32());
        Assert.Equal(3, (await owner.GetFromJsonAsync<JsonElement[]>($"/api/projects/{projectId}/members"))!.Length);
    }

    [Fact]
    public async Task The_database_refuses_to_change_or_delete_an_audit_entry()
    {
        await app.SignUpAsync("Aud It", "aud@w12.dev", "Audit Co");
        var again = app.Client();
        await again.PostAsJsonAsync("/api/auth/signin", new { email = "aud@w12.dev", password = "wrong password!", remember = true });
        await using var scope = app.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<OrgsDbContext>();
        Assert.True(await db.Audit.IgnoreQueryFilters().AnyAsync(e => e.Action == AuditActions.SignInFailed));

        foreach (var sql in new[] { "UPDATE orgs.audit_entries SET detail = 'x'", "DELETE FROM orgs.audit_entries", "TRUNCATE orgs.audit_entries", "SET pm.audit_purge = 'on'; DELETE FROM orgs.audit_entries" })
        {
            var ex = await Assert.ThrowsAsync<Npgsql.PostgresException>(() => db.Database.ExecuteSqlRawAsync(sql));
            Assert.Contains("append-only", ex.MessageText);
        }
    }

    private static async Task<Guid> IdAsync(HttpClient c) => (await c.GetFromJsonAsync<JsonElement>("/api/auth/me")).GetProperty("userId").GetGuid();

    private static async Task Ok(HttpResponseMessage res) => Assert.True(res.IsSuccessStatusCode, $"{res.RequestMessage?.RequestUri} → {(int)res.StatusCode} {await res.Content.ReadAsStringAsync()}");

    private static async Task<JsonElement> Json(HttpResponseMessage res)
    {
        await Ok(res);
        return await res.Content.ReadFromJsonAsync<JsonElement>();
    }
}
