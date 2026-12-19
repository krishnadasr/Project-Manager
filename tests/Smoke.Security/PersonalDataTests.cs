using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Platform;
using TestSupport;

namespace Smoke.Security;

/// <summary>Week 7 privacy: "Download my data" returns only my data; "Delete account" is blocked for a sole Owner; the operator inbox is private.</summary>
public sealed class PersonalDataTests(TestApp app) : IClassFixture<TestApp>
{
    [Fact]
    public async Task Data_export_returns_only_my_data()
    {
        var owner = await app.SignUpAsync("Olga Owner", "olga@export.dev", "Export Co");
        var projectId = await TestApp.CreateProjectAsync(owner, "Exported", "EXP");
        var dev = await app.InviteAndJoinAsync(owner, "Dan Dev", "dan@export.dev", OrgRole.Member);
        await app.SignUpAsync("Ozzy Other", "ozzy@elsewhere.dev", "Elsewhere");
        var ticket = await (await owner.PostAsJsonAsync($"/api/projects/{projectId}/tickets", new { type = "Task", title = "Shared ticket" })).Content.ReadFromJsonAsync<JsonElement>();
        var ticketId = ticket.GetProperty("id").GetGuid();
        await owner.PostAsJsonAsync($"/api/projects/{projectId}/members", new { email = "dan@export.dev", role = "Developer" });
        Assert.Equal(HttpStatusCode.Created, (await owner.PostAsJsonAsync($"/api/tickets/{ticketId}/comments", new { body = "Olga private note" })).StatusCode);
        Assert.Equal(HttpStatusCode.Created, (await dev.PostAsJsonAsync($"/api/tickets/{ticketId}/comments", new { body = "Dan comment" })).StatusCode);

        var export = await (await dev.GetAsync("/api/me/export")).Content.ReadAsStringAsync();

        Assert.Contains("dan@export.dev", export);
        Assert.Contains("Dan comment", export);
        Assert.DoesNotContain("Olga private note", export);
        Assert.DoesNotContain("olga@export.dev", export);
        Assert.DoesNotContain("ozzy@elsewhere.dev", export);
        Assert.Equal(HttpStatusCode.Unauthorized, (await app.Client().GetAsync("/api/me/export")).StatusCode);
    }

    [Fact]
    public async Task Delete_is_blocked_for_the_sole_owner_and_anonymizes_a_member()
    {
        var owner = await app.SignUpAsync("Sole Owner", "sole@delete.dev", "Delete Co");
        var member = await app.InviteAndJoinAsync(owner, "Mia Member", "mia@delete.dev", OrgRole.Member);

        var blocked = await owner.PostAsJsonAsync("/api/me/delete", new { password = TestApp.Password });
        var wrongPassword = await member.PostAsJsonAsync("/api/me/delete", new { password = "not my password" });
        var deleted = await member.PostAsJsonAsync("/api/me/delete", new { password = TestApp.Password });

        Assert.Equal(HttpStatusCode.Conflict, blocked.StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, wrongPassword.StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, deleted.StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await member.GetAsync("/api/auth/me")).StatusCode);
        var members = await owner.GetStringAsync("/api/org/members");
        Assert.DoesNotContain("mia@delete.dev", members);
        var signIn = await app.Client().PostAsJsonAsync("/api/auth/signin", new { email = "mia@delete.dev", password = TestApp.Password });
        Assert.Equal(HttpStatusCode.Unauthorized, signIn.StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await owner.GetAsync("/api/auth/me")).StatusCode);
    }

    [Fact]
    public async Task Operator_inbox_is_404_for_everyone_but_the_operators()
    {
        var orgOwner = await app.SignUpAsync("Org Owner", "boss@inbox.dev", "Inbox Co");
        var op = await app.SignUpAsync("Op Erator", TestApp.OperatorEmail, "Ops");

        Assert.Equal(HttpStatusCode.NotFound, (await orgOwner.GetAsync("/api/admin/inbox")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await app.Client().GetAsync("/api/admin/inbox")).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await op.GetAsync("/api/admin/inbox")).StatusCode);
    }
}
