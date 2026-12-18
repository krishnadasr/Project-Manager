using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Platform;
using TestSupport;

namespace Modules.Orgs.Tests;

public sealed class RolesTests(TestApp app) : IClassFixture<TestApp>
{
    [Fact]
    public async Task Invited_person_joins_with_the_given_role_and_manager_line()
    {
        var owner = await app.SignUpAsync("Olga Owner", "olga@roles.dev", "Roles Inc");
        var dev = await app.InviteAndJoinAsync(owner, "Dev Dan", "dan@roles.dev", OrgRole.Member);

        var me = await dev.GetFromJsonAsync<JsonElement>("/api/auth/me");
        Assert.Equal("Member", me.GetProperty("orgRole").GetString());
        Assert.Equal("Roles Inc", me.GetProperty("orgName").GetString());

        // Manager line: Dan reports to Olga.
        var members = await owner.GetFromJsonAsync<JsonElement[]>("/api/org/members");
        var olgaId = members!.Single(m => m.GetProperty("email").GetString() == "olga@roles.dev").GetProperty("userId").GetString();
        var danId = me.GetProperty("userId").GetString();
        var patch = await owner.PatchAsJsonAsync($"/api/org/members/{danId}", new { reportsToUserId = olgaId });
        Assert.Equal(HttpStatusCode.NoContent, patch.StatusCode);

        // A Member can't change roles (server-side check).
        var promote = await dev.PatchAsJsonAsync($"/api/org/members/{danId}", new { role = "Admin" });
        Assert.Equal(HttpStatusCode.Forbidden, promote.StatusCode);
    }

    [Fact]
    public async Task Free_plan_blocks_the_eleventh_user()
    {
        var owner = await app.SignUpAsync("Fay Full", "fay@full.dev", "Full Co");
        for (var i = 1; i <= 9; i++)
        {
            var ok = await owner.PostAsJsonAsync("/api/org/invites", new { email = $"p{i}@full.dev", role = "Member" });
            Assert.Equal(HttpStatusCode.NoContent, ok.StatusCode);
        }

        var eleventh = await owner.PostAsJsonAsync("/api/org/invites", new { email = "p10@full.dev", role = "Member" });

        Assert.Equal(HttpStatusCode.Conflict, eleventh.StatusCode);
        var body = await eleventh.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal("plan-limit", body.GetProperty("type").GetString());
        Assert.Contains("up to 10 users", body.GetProperty("title").GetString());
    }
}
