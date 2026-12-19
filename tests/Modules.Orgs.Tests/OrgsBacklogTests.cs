using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Accounts.Infrastructure;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Orgs.Infrastructure;
using Platform;
using TestSupport;

namespace Modules.Orgs.Tests;

/// <summary>Milestone 2: the deferred Week 1 roles and invite cases from TEST-PLAN.md.</summary>
public sealed class OrgsBacklogTests(TestApp app) : IClassFixture<TestApp>
{
    [Fact]
    public async Task Accept_rechecks_the_limit_when_two_invites_race_for_the_last_seat()
    {
        var owner = await app.SignUpAsync("Ria Race", "ria@race.ob.dev", "Race Co");
        for (var i = 1; i <= 8; i++)
        {
            await app.InviteAndJoinAsync(owner, $"Mem {i}", $"m{i}@race.ob.dev", OrgRole.Member);
        }

        await owner.PostAsJsonAsync("/api/org/invites", new { email = "a@race.ob.dev", role = "Member" });
        await SetInviteExpiry("a@race.ob.dev", DateTimeOffset.UtcNow.AddDays(-1));
        Assert.Equal(HttpStatusCode.NoContent, (await owner.PostAsJsonAsync("/api/org/invites", new { email = "b@race.ob.dev", role = "Member" })).StatusCode);
        await SetInviteExpiry("a@race.ob.dev", DateTimeOffset.UtcNow.AddDays(6));

        await app.AcceptLatestInviteAsync("Ann A", "a@race.ob.dev");
        var token = app.Emails.LastLink("b@race.ob.dev")["token"];
        var late = await app.Client().PostAsJsonAsync($"/api/invites/{Uri.EscapeDataString(token)}/accept", new { name = "Ben B", password = TestApp.Password, acceptTerms = true });

        Assert.Equal(HttpStatusCode.Conflict, late.StatusCode);
        Assert.Equal(10, (await owner.GetFromJsonAsync<JsonElement[]>("/api/org/members"))!.Length);
        await using var scope = app.Services.CreateAsyncScope();
        Assert.False(await scope.ServiceProvider.GetRequiredService<AccountsDbContext>().Users.AnyAsync(u => u.Email == "b@race.ob.dev")); // no orphan account
    }

    [Fact]
    public async Task Only_an_Owner_grants_Owner_and_the_last_Owner_cannot_be_demoted()
    {
        var owner = await app.SignUpAsync("Oli Own", "oli@own.ob.dev", "Own Co");
        var admin = await app.InviteAndJoinAsync(owner, "Ada Admin", "ada@own.ob.dev", OrgRole.Admin);
        var mem = await app.InviteAndJoinAsync(owner, "Mo Mem", "mo@own.ob.dev", OrgRole.Member);
        var ids = await IdsAsync(owner);

        Assert.Equal(HttpStatusCode.Forbidden, (await admin.PatchAsJsonAsync($"/api/org/members/{ids["mo@own.ob.dev"]}", new { role = "Owner" })).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await admin.PatchAsJsonAsync($"/api/org/members/{ids["oli@own.ob.dev"]}", new { role = "Member" })).StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, (await owner.PatchAsJsonAsync($"/api/org/members/{ids["oli@own.ob.dev"]}", new { role = "Admin" })).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, (await owner.PatchAsJsonAsync($"/api/org/members/{ids["mo@own.ob.dev"]}", new { role = "Owner" })).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, (await owner.PatchAsJsonAsync($"/api/org/members/{ids["oli@own.ob.dev"]}", new { role = "Admin" })).StatusCode);
        Assert.Equal("Owner", (await mem.GetFromJsonAsync<JsonElement>("/api/auth/me")).GetProperty("orgRole").GetString());
    }

    [Fact]
    public async Task Reports_to_refuses_self_and_cycles_and_clears_with_null()
    {
        var owner = await app.SignUpAsync("Rex Rep", "rex@rep.ob.dev", "Rep Co");
        await app.InviteAndJoinAsync(owner, "Abe A", "abe@rep.ob.dev", OrgRole.Member);
        await app.InviteAndJoinAsync(owner, "Bea B", "bea@rep.ob.dev", OrgRole.Member);
        var ids = await IdsAsync(owner);
        var (a, b) = (ids["abe@rep.ob.dev"], ids["bea@rep.ob.dev"]);

        Assert.Equal(HttpStatusCode.BadRequest, (await owner.PatchAsJsonAsync($"/api/org/members/{a}", new { reportsToUserId = a })).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, (await owner.PatchAsJsonAsync($"/api/org/members/{a}", new { reportsToUserId = b })).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await owner.PatchAsJsonAsync($"/api/org/members/{b}", new { reportsToUserId = a })).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, (await owner.PatchAsJsonAsync($"/api/org/members/{a}", new { reportsToUserId = (string?)null })).StatusCode);
        var abe = (await owner.GetFromJsonAsync<JsonElement[]>("/api/org/members"))!.Single(m => m.GetProperty("email").GetString() == "abe@rep.ob.dev");
        Assert.Equal(JsonValueKind.Null, abe.GetProperty("reportsToUserId").ValueKind);
    }

    [Fact]
    public async Task Expired_invite_is_410_resend_kills_the_old_link_and_cancel_removes_it()
    {
        var owner = await app.SignUpAsync("Ivy Inv", "ivy@inv.ob.dev", "Inv Co");
        await owner.PostAsJsonAsync("/api/org/invites", new { email = "old@inv.ob.dev", role = "Member" });
        var first = app.Emails.LastLink("old@inv.ob.dev")["token"];
        var inviteId = (await owner.GetFromJsonAsync<JsonElement[]>("/api/org/invites"))![0].GetProperty("id").GetGuid();

        Assert.Equal(HttpStatusCode.NoContent, (await owner.PostAsync($"/api/org/invites/{inviteId}/resend", null)).StatusCode);
        Assert.Equal(HttpStatusCode.Gone, (await Accept(first)).StatusCode);

        await SetInviteExpiry("old@inv.ob.dev", DateTimeOffset.UtcNow.AddMinutes(-1));
        Assert.Equal(HttpStatusCode.Gone, (await Accept(app.Emails.LastLink("old@inv.ob.dev")["token"])).StatusCode);

        await owner.PostAsJsonAsync("/api/org/invites", new { email = "gone@inv.ob.dev", role = "Member" });
        var gone = (await owner.GetFromJsonAsync<JsonElement[]>("/api/org/invites"))!.Single(i => i.GetProperty("email").GetString() == "gone@inv.ob.dev");
        Assert.Equal(HttpStatusCode.NoContent, (await owner.DeleteAsync($"/api/org/invites/{gone.GetProperty("id")}")).StatusCode);
        Assert.Equal(HttpStatusCode.Gone, (await Accept(app.Emails.LastLink("gone@inv.ob.dev")["token"])).StatusCode);
    }

    [Fact]
    public async Task Existing_account_accepts_with_its_password_and_a_wrong_one_is_401()
    {
        await app.SignUpAsync("Exa Ist", "exa@ex.ob.dev", "Exa Home");
        var owner = await app.SignUpAsync("Ota Two", "ota@ex.ob.dev", "Second Org");
        await owner.PostAsJsonAsync("/api/org/invites", new { email = "exa@ex.ob.dev", role = "Member" });
        var token = app.Emails.LastLink("exa@ex.ob.dev")["token"];

        Assert.Equal(HttpStatusCode.Unauthorized, (await app.Client().PostAsJsonAsync($"/api/invites/{Uri.EscapeDataString(token)}/accept", new { password = "not my password" })).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, (await app.Client().PostAsJsonAsync($"/api/invites/{Uri.EscapeDataString(token)}/accept", new { password = TestApp.Password })).StatusCode);
    }

    [Fact]
    public async Task Permissions_endpoint_matches_Permissions_cs()
    {
        var owner = await app.SignUpAsync("Pam Perm", "pam@perm.ob.dev", "Perm Co");
        var json = await owner.GetFromJsonAsync<JsonElement>("/api/permissions");

        foreach (var (role, perms) in Permissions.Project)
        {
            Assert.Equal(perms, json.GetProperty("project").GetProperty(role.ToString()).EnumerateArray().Select(p => p.GetString()));
        }

        foreach (var (role, perms) in Permissions.Org)
        {
            Assert.Equal(perms, json.GetProperty("org").GetProperty(role.ToString()).EnumerateArray().Select(p => p.GetString()));
        }
    }

    private Task<HttpResponseMessage> Accept(string token) =>
        app.Client().PostAsJsonAsync($"/api/invites/{Uri.EscapeDataString(token)}/accept", new { name = "New One", password = TestApp.Password, acceptTerms = true });

    private static async Task<Dictionary<string, string>> IdsAsync(HttpClient owner) =>
        (await owner.GetFromJsonAsync<JsonElement[]>("/api/org/members"))!.ToDictionary(m => m.GetProperty("email").GetString()!, m => m.GetProperty("userId").GetString()!);

    private async Task SetInviteExpiry(string email, DateTimeOffset at)
    {
        await using var scope = app.Services.CreateAsyncScope();
        await scope.ServiceProvider.GetRequiredService<OrgsDbContext>().Invites.IgnoreQueryFilters().Where(i => i.Email == email && i.AcceptedAt == null)
            .ExecuteUpdateAsync(s => s.SetProperty(i => i.ExpiresAt, at));
    }
}
