using System.Net;
using System.Net.Http.Json;
using Accounts.Infrastructure;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using TestSupport;

namespace Modules.Accounts.Tests;

/// <summary>Milestone 2: the deferred Week 1 sign-in cases from TEST-PLAN.md (lockout, verify and reset links).</summary>
public sealed class AccountsBacklogTests(TestApp app) : IClassFixture<TestApp>
{
    private const string NewPassword = "brand new horse staple";

    [Fact]
    public async Task Lockout_lasts_15_minutes_and_ends_on_its_own()
    {
        var client = await LockedAsync("end");
        Assert.Equal(TimeSpan.FromMinutes(15), app.Services.GetRequiredService<IOptions<IdentityOptions>>().Value.Lockout.DefaultLockoutTimeSpan);

        await using (var scope = app.Services.CreateAsyncScope())
        {
            await scope.ServiceProvider.GetRequiredService<AccountsDbContext>().Users.Where(u => u.Email == "lou@end.ab.dev")
                .ExecuteUpdateAsync(s => s.SetProperty(u => u.LockoutEnd, DateTimeOffset.UtcNow.AddSeconds(-1)));
        }

        Assert.Equal(HttpStatusCode.NoContent, (await SignIn(client, "lou@end.ab.dev", TestApp.Password)).StatusCode);
    }

    [Fact]
    public async Task Reset_clears_the_lockout_the_old_password_stops_working_and_the_link_works_once()
    {
        var client = await LockedAsync("rst");
        await client.PostAsJsonAsync("/api/auth/forgot-password", new { email = "lou@rst.ab.dev" });
        var link = app.Emails.LastLink("lou@rst.ab.dev");

        Assert.Equal(HttpStatusCode.NoContent, (await Reset(client, link, NewPassword)).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await Reset(client, link, "another horse staple")).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await SignIn(client, "lou@rst.ab.dev", TestApp.Password)).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, (await SignIn(client, "lou@rst.ab.dev", NewPassword)).StatusCode);
    }

    [Fact]
    public async Task Reset_link_is_sent_only_to_confirmed_accounts_and_a_tampered_token_is_400()
    {
        var client = app.Client();
        await client.PostAsJsonAsync("/api/auth/signup", new { name = "Una Ver", email = "una@unv.ab.dev", password = TestApp.Password, orgName = "Unv", acceptTerms = true });
        var before = app.Emails.To("una@unv.ab.dev").Count;
        Assert.Equal(HttpStatusCode.Accepted, (await client.PostAsJsonAsync("/api/auth/forgot-password", new { email = "una@unv.ab.dev" })).StatusCode);
        Assert.Equal(before, app.Emails.To("una@unv.ab.dev").Count);

        await app.SignUpAsync("Tam Per", "tam@tmp.ab.dev", "Tmp");
        await client.PostAsJsonAsync("/api/auth/forgot-password", new { email = "tam@tmp.ab.dev" });
        var link = app.Emails.LastLink("tam@tmp.ab.dev");
        link["token"] = link["token"][..^4] + "AAAA";
        Assert.Equal(HttpStatusCode.BadRequest, (await Reset(client, link, NewPassword)).StatusCode);
    }

    [Fact]
    public async Task Verify_link_with_a_tampered_token_or_another_user_id_is_refused()
    {
        var client = app.Client();
        await client.PostAsJsonAsync("/api/auth/signup", new { name = "Vic Ver", email = "vic@ver.ab.dev", password = TestApp.Password, orgName = "Ver", acceptTerms = true });
        var link = app.Emails.LastLink("vic@ver.ab.dev");

        var tampered = await client.PostAsJsonAsync("/api/auth/verify-email", new { userId = link["userId"], token = link["token"][..^4] + "AAAA" });
        var otherUser = await client.PostAsJsonAsync("/api/auth/verify-email", new { userId = Guid.CreateVersion7().ToString(), token = link["token"] });

        Assert.False(tampered.IsSuccessStatusCode);
        Assert.False(otherUser.IsSuccessStatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await SignIn(client, "vic@ver.ab.dev", TestApp.Password)).StatusCode);
    }

    [Fact]
    public void Verify_links_live_24_h_and_reset_links_30_minutes()
    {
        var verify = app.Services.GetRequiredService<IOptionsMonitor<DataProtectionTokenProviderOptions>>().Get(TokenOptions.DefaultProvider);
        Assert.Equal(TimeSpan.FromDays(1), verify.TokenLifespan);

        var resetType = typeof(AccountsDbContext).Assembly.GetTypes().Single(t => t.Name == "ResetTokenOptions");
        var options = app.Services.GetRequiredService(typeof(IOptions<>).MakeGenericType(resetType));
        var reset = (DataProtectionTokenProviderOptions)options.GetType().GetProperty("Value")!.GetValue(options)!;
        Assert.Equal(TimeSpan.FromMinutes(30), reset.TokenLifespan);
    }

    private async Task<HttpClient> LockedAsync(string tag)
    {
        var email = $"lou@{tag}.ab.dev";
        var client = await app.SignUpAsync("Lou Lock", email, $"Lock {tag}");
        await client.PostAsync("/api/auth/signout", null);
        for (var i = 0; i < 5; i++)
        {
            await SignIn(client, email, "wrong password!");
        }

        Assert.Equal((HttpStatusCode)423, (await SignIn(client, email, TestApp.Password)).StatusCode);
        return client;
    }

    private static Task<HttpResponseMessage> SignIn(HttpClient client, string email, string password) =>
        client.PostAsJsonAsync("/api/auth/signin", new { email, password });

    private static Task<HttpResponseMessage> Reset(HttpClient client, Dictionary<string, string> link, string password) =>
        client.PostAsJsonAsync("/api/auth/reset-password", new { email = link["email"], token = link["token"], password });
}
