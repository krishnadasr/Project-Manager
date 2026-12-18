using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Accounts.Infrastructure;
using Microsoft.AspNetCore.Hosting;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using TestSupport;

namespace Modules.Accounts.Tests;

/// <summary>Milestone 1 "must for beta": lockout, rate limit, duplicate sign-up.</summary>
public sealed class SignInGuardTests(TestApp app) : IClassFixture<TestApp>
{
    [Fact]
    public async Task Five_wrong_passwords_lock_the_account()
    {
        var client = await app.SignUpAsync("Lou Lock", "lou@lock.dev", "Lock Co");
        await client.PostAsync("/api/auth/signout", null);
        for (var i = 0; i < 5; i++)
            await client.PostAsJsonAsync("/api/auth/signin", new { email = "lou@lock.dev", password = "wrong password!" });

        var right = await client.PostAsJsonAsync("/api/auth/signin", new { email = "lou@lock.dev", password = TestApp.Password });

        Assert.Equal((HttpStatusCode)423, right.StatusCode);
        Assert.Equal("locked-out", (await right.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("type").GetString());
    }

    [Fact]
    public async Task Auth_calls_over_the_limit_get_429_and_other_endpoints_do_not()
    {
        using var limited = app.WithWebHostBuilder(b => b.UseSetting("RateLimits:Auth:PermitPerMinute", "3"));
        var client = limited.CreateClient();
        client.DefaultRequestHeaders.Add("X-Requested-With", "XMLHttpRequest");

        var codes = new List<HttpStatusCode>();
        for (var i = 0; i < 4; i++)
            codes.Add((await client.PostAsJsonAsync("/api/auth/signin", new { email = "nobody@limit.dev", password = "x" })).StatusCode);

        Assert.DoesNotContain(HttpStatusCode.TooManyRequests, codes.Take(3));
        Assert.Equal(HttpStatusCode.TooManyRequests, codes[3]);
        Assert.Equal(HttpStatusCode.Unauthorized, (await client.GetAsync("/api/auth/me")).StatusCode);
    }

    [Fact]
    public async Task Sign_up_with_an_existing_email_in_other_case_is_409()
    {
        await app.SignUpAsync("Mia Case", "mia@case.dev", "Case Co");
        var again = await app.Client().PostAsJsonAsync("/api/auth/signup",
            new { name = "Mia Two", email = "MIA@Case.dev", password = TestApp.Password, orgName = "Case Two", acceptTerms = true });
        Assert.Equal(HttpStatusCode.Conflict, again.StatusCode);
    }

    [Fact]
    public async Task Beta_sign_up_needs_one_of_the_invite_codes()
    {
        using var beta = app.WithWebHostBuilder(b => b.UseSetting("Beta:SignupCodes", "ALPHA-ONE, BRAVO-TWO"));
        var client = beta.CreateClient();
        client.DefaultRequestHeaders.Add("X-Requested-With", "XMLHttpRequest");
        object Body(string email, string? code) => new { name = "Bea Beta", email, password = TestApp.Password, orgName = "Beta Co", acceptTerms = true, inviteCode = code };

        var none = await client.PostAsJsonAsync("/api/auth/signup", Body("bea@beta.dev", null));
        var wrong = await client.PostAsJsonAsync("/api/auth/signup", Body("bea@beta.dev", "guess"));
        var right = await client.PostAsJsonAsync("/api/auth/signup", Body("bea@beta.dev", " bravo-two "));

        Assert.Equal((HttpStatusCode.BadRequest, HttpStatusCode.BadRequest, HttpStatusCode.Accepted), (none.StatusCode, wrong.StatusCode, right.StatusCode));
        Assert.True((await none.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("errors").TryGetProperty("inviteCode", out _));
    }

    [Fact]
    public async Task Signing_keys_live_in_the_database_and_ready_probe_answers()
    {
        await app.SignUpAsync("Kim Keys", "kim@keys.dev", "Keys Co");
        await using var scope = app.Services.CreateAsyncScope();
        Assert.NotEmpty(await scope.ServiceProvider.GetRequiredService<AccountsDbContext>().DataProtectionKeys.ToListAsync());
        Assert.Equal(HttpStatusCode.OK, (await app.Client().GetAsync("/api/health/ready")).StatusCode);
    }
}
