using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Accounts.Infrastructure;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using TestSupport;

namespace Modules.Accounts.Tests;

/// <summary>Week 12: two-factor sign-in with Identity's authenticator.</summary>
public sealed class Week12TwoFactorTests(TestApp app) : IClassFixture<TestApp>
{
    [Fact]
    public async Task With_two_factor_on_the_password_alone_gives_no_session_and_a_code_does()
    {
        var user = await app.SignUpAsync("Tom Totp", "tom@w12.dev");
        var (key, codes) = await TurnOnAsync(user);
        Assert.Equal(10, codes.Length);

        var client = app.Client();
        var first = await client.PostAsJsonAsync("/api/auth/signin", new { email = "tom@w12.dev", password = TestApp.Password, remember = true });
        Assert.True((await first.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("twoFactor").GetBoolean());
        Assert.Equal(HttpStatusCode.Unauthorized, (await client.GetAsync("/api/auth/me")).StatusCode);

        Assert.Equal(HttpStatusCode.BadRequest, (await client.PostAsJsonAsync("/api/auth/two-factor", new { code = "abcdef" })).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, (await client.PostAsJsonAsync("/api/auth/two-factor", new { code = Totp.Code(key), rememberDevice = true })).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await client.GetAsync("/api/auth/me")).StatusCode);

        // Remembered device: the next sign-in on this browser needs no code.
        await client.PostAsync("/api/auth/signout", null);
        await client.PostAsJsonAsync("/api/auth/signin", new { email = "tom@w12.dev", password = TestApp.Password, remember = true });
        Assert.Equal(HttpStatusCode.OK, (await client.GetAsync("/api/auth/me")).StatusCode);
    }

    [Fact]
    public async Task Opening_the_setup_page_keeps_other_devices_signed_in_and_the_newest_key_counts()
    {
        var user = await app.SignUpAsync("Sid Setup", "sid@w12.dev");
        var stamp = await StampAsync();
        await user.PostAsync("/api/me/two-factor/setup", null);
        var (key, _) = await TurnOnAsync(user, () => StampAsync().ContinueWith(s => Assert.Equal(stamp, s.Result)));
        Assert.NotEqual(stamp, await StampAsync()); // turning it on still ends the other sessions
        Assert.NotEmpty(key);

        async Task<string?> StampAsync()
        {
            await using var scope = app.Services.CreateAsyncScope();
            return await scope.ServiceProvider.GetRequiredService<AccountsDbContext>().Users.Where(u => u.Email == "sid@w12.dev").Select(u => u.SecurityStamp).SingleAsync();
        }
    }

    [Fact]
    public async Task A_recovery_code_works_once_and_is_stored_hashed()
    {
        var user = await app.SignUpAsync("Rae Cover", "rae@w12.dev");
        var (_, codes) = await TurnOnAsync(user);
        await using (var scope = app.Services.CreateAsyncScope())
        {
            var tokens = await scope.ServiceProvider.GetRequiredService<AccountsDbContext>().UserTokens.Select(t => t.Value!).ToListAsync();
            Assert.DoesNotContain(tokens, t => t.Contains(codes[0]));
        }

        Assert.Equal(HttpStatusCode.NoContent, await RecoverAsync(codes[0]));
        Assert.Equal(HttpStatusCode.BadRequest, await RecoverAsync(codes[0]));

        async Task<HttpStatusCode> RecoverAsync(string code)
        {
            var client = app.Client();
            await client.PostAsJsonAsync("/api/auth/signin", new { email = "rae@w12.dev", password = TestApp.Password, remember = true });
            return (await client.PostAsJsonAsync("/api/auth/two-factor", new { code, recovery = true })).StatusCode;
        }
    }

    private static async Task<(string Key, string[] Codes)> TurnOnAsync(HttpClient client, Func<Task>? beforeEnable = null)
    {
        var setup = await (await client.PostAsync("/api/me/two-factor/setup", null)).Content.ReadFromJsonAsync<JsonElement>();
        var key = setup.GetProperty("key").GetString()!;
        if (beforeEnable is not null)
        {
            await beforeEnable();
        }

        var on = await client.PostAsJsonAsync("/api/me/two-factor/enable", new { code = Totp.Code(key) });
        Assert.True(on.IsSuccessStatusCode, await on.Content.ReadAsStringAsync());
        return (key, (await on.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("recoveryCodes").Deserialize<string[]>()!);
    }
}
