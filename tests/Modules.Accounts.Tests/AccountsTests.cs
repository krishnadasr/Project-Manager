using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using TestSupport;

namespace Modules.Accounts.Tests;

public sealed class AccountsTests(TestApp app) : IClassFixture<TestApp>
{
    [Fact]
    public async Task Sign_up_verify_then_sign_in()
    {
        var client = await app.SignUpAsync("Asha K", "asha@acme.dev", "Acme Dev");

        // Verifying signs you in; you own the new Free org.
        var me = await client.GetFromJsonAsync<JsonElement>("/api/auth/me");
        Assert.Equal("Owner", me.GetProperty("orgRole").GetString());
        Assert.Equal("Acme Dev", me.GetProperty("orgName").GetString());

        Assert.Equal(HttpStatusCode.NoContent, (await client.PostAsync("/api/auth/signout", null)).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await client.GetAsync("/api/auth/me")).StatusCode);

        var signIn = await client.PostAsJsonAsync("/api/auth/signin", new { email = "asha@acme.dev", password = TestApp.Password });
        Assert.Equal(HttpStatusCode.NoContent, signIn.StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await client.GetAsync("/api/auth/me")).StatusCode);
    }

    [Fact]
    public async Task Unverified_user_cannot_sign_in()
    {
        var client = app.Client();
        await client.PostAsJsonAsync("/api/auth/signup",
            new { name = "Ravi N", email = "ravi@acme.dev", password = TestApp.Password, orgName = "Ravi Co", acceptTerms = true });

        var signIn = await client.PostAsJsonAsync("/api/auth/signin", new { email = "ravi@acme.dev", password = TestApp.Password });

        Assert.Equal(HttpStatusCode.Forbidden, signIn.StatusCode);
        Assert.Equal("email-not-verified", (await signIn.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("type").GetString());
        Assert.Equal(HttpStatusCode.Unauthorized, (await client.GetAsync("/api/auth/me")).StatusCode);
    }
}
