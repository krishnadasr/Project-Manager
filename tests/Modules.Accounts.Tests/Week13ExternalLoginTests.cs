using System.Net;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using Accounts.Infrastructure;
using Microsoft.AspNetCore.Authentication.Google;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.AspNetCore.WebUtilities;
using Microsoft.Extensions.DependencyInjection;
using TestSupport;

namespace Modules.Accounts.Tests;

/// <summary>Week 13 task 4: Google sign-in through the real handler; only Google's own two web calls are faked.</summary>
public sealed class Week13ExternalLoginTests(TestApp app) : IClassFixture<TestApp>
{
    /// <summary>Google as the handler sees it: hands out a token, then says who it is.</summary>
    private sealed class FakeGoogle : HttpMessageHandler
    {
        public string Sub { get; set; } = "";
        public string Email { get; set; } = "";
        public bool Verified { get; set; } = true;

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            var json = request.Method == HttpMethod.Post
                ? """{"access_token":"t","token_type":"Bearer","expires_in":3600}"""
                : JsonSerializer.Serialize(new { sub = Sub, name = "Gina Google", email = Email, email_verified = Verified });
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(json, Encoding.UTF8, "application/json") });
        }
    }

    private readonly FakeGoogle _google = new();

    private WebApplicationFactory<Program> SwitchedOn() => app.WithWebHostBuilder(b =>
    {
        b.UseSetting("Auth:External:Enabled", "true");
        b.UseSetting("Auth:Google:ClientId", "test-client");
        b.UseSetting("Auth:Google:ClientSecret", "test-only");
        b.UseSetting("App:BaseUrl", "https://app.test");
        b.ConfigureTestServices(s => s.PostConfigure<GoogleOptions>(GoogleDefaults.AuthenticationScheme, o => o.Backchannel = new HttpClient(_google)));
    });

    private static HttpClient Browser(WebApplicationFactory<Program> on)
    {
        var client = on.CreateClient(new WebApplicationFactoryClientOptions { AllowAutoRedirect = false, HandleCookies = true, BaseAddress = new Uri("https://app.test") });
        client.DefaultRequestHeaders.Add("X-Requested-With", "XMLHttpRequest");
        return client;
    }

    /// <summary>Goes to Google and back; answers where the app sends the browser then.</summary>
    private static async Task<string> GoAsync(HttpClient browser, string returnUrl = "/app")
    {
        var start = await browser.GetAsync($"/api/auth/external/google/start?returnUrl={Uri.EscapeDataString(returnUrl)}");
        Assert.Equal(HttpStatusCode.Redirect, start.StatusCode);
        Assert.Equal("accounts.google.com", start.Headers.Location!.Host);
        var query = QueryHelpers.ParseQuery(start.Headers.Location.Query);
        Assert.Equal("https://app.test/api/auth/external/google/callback", query["redirect_uri"]);
        var callback = await browser.GetAsync($"/api/auth/external/google/callback?code=c&state={Uri.EscapeDataString(query["state"]!)}");
        Assert.Equal(HttpStatusCode.Redirect, callback.StatusCode);
        var done = await browser.GetAsync(callback.Headers.Location);
        Assert.Equal(HttpStatusCode.Redirect, done.StatusCode);
        return done.Headers.Location!.OriginalString;
    }

    private static async Task<bool> SignedInAsync(HttpClient browser) => (await browser.GetAsync("/api/auth/me")).StatusCode == HttpStatusCode.OK;

    [Fact]
    public async Task An_existing_password_account_is_connected_only_after_its_password_was_used()
    {
        await app.SignUpAsync("Pat Password", "pat@w13x.dev", "Pat Co");
        await using var on = SwitchedOn();
        (_google.Sub, _google.Email) = ("g-pat", "Pat@w13x.dev");
        var browser = Browser(on);

        Assert.StartsWith("/app/sign-in?external=link", await GoAsync(browser));
        Assert.False(await SignedInAsync(browser));
        Assert.Equal(HttpStatusCode.Unauthorized, (await browser.PostAsync("/api/auth/external/link", null)).StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, (await browser.PostAsJsonAsync("/api/auth/external/signup", new { name = "Pat", orgName = "Other", acceptTerms = true })).StatusCode);
        // Trying again changes nothing: it is still not connected.
        Assert.StartsWith("/app/sign-in?external=link", await GoAsync(browser));

        Assert.Equal(HttpStatusCode.NoContent, (await browser.PostAsJsonAsync("/api/auth/signin", new { email = "pat@w13x.dev", password = TestApp.Password })).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, (await browser.PostAsync("/api/auth/external/link", null)).StatusCode);

        // From now on Google alone is enough, on another browser too, and only pages of the app are opened afterwards.
        var other = Browser(on);
        Assert.Equal("/app/my-day", await GoAsync(other, "/app/my-day"));
        Assert.True(await SignedInAsync(other));
        Assert.Equal("/app", await GoAsync(Browser(on), "https://evil.example/app"));

        Assert.Equal(HttpStatusCode.NoContent, (await other.DeleteAsync("/api/me/external-logins/google")).StatusCode);
        Assert.StartsWith("/app/sign-in?external=link", await GoAsync(Browser(on)));
    }

    [Fact]
    public async Task Someone_else_signed_in_cannot_pick_up_the_waiting_login()
    {
        await app.SignUpAsync("Ann One", "ann@w13y.dev", "Ann Co");
        await app.SignUpAsync("Bo Two", "bo@w13y.dev", "Bo Co");
        await using var on = SwitchedOn();
        (_google.Sub, _google.Email) = ("g-ann", "ann@w13y.dev");
        var browser = Browser(on);
        await GoAsync(browser);
        await browser.PostAsJsonAsync("/api/auth/signin", new { email = "bo@w13y.dev", password = TestApp.Password });
        Assert.Equal(HttpStatusCode.BadRequest, (await browser.PostAsync("/api/auth/external/link", null)).StatusCode);
    }

    [Fact]
    public async Task A_new_person_gets_an_org_and_an_unproven_address_is_verified_first()
    {
        await using var on = SwitchedOn();
        (_google.Sub, _google.Email) = ("g-new", "new@w13x.dev");
        var browser = Browser(on);
        Assert.Equal("/app/sign-up?external=1", await GoAsync(browser));
        Assert.Equal("new@w13x.dev", (await browser.GetFromJsonAsync<JsonElement>("/api/auth/external/pending")).GetProperty("email").GetString());
        Assert.Equal(HttpStatusCode.BadRequest, (await browser.PostAsJsonAsync("/api/auth/external/signup", new { name = "Gina", orgName = "New Co", acceptTerms = false })).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await browser.PostAsJsonAsync("/api/auth/external/signup", new { name = "Gina", orgName = "New Co", acceptTerms = true })).StatusCode);
        Assert.Equal("Owner", (await browser.GetFromJsonAsync<JsonElement>("/api/auth/me")).GetProperty("orgRole").GetString());
        Assert.Equal(HttpStatusCode.Conflict, (await browser.DeleteAsync("/api/me/external-logins/google")).StatusCode); // the only way in

        (_google.Sub, _google.Email, _google.Verified) = ("g-unsure", "unsure@w13x.dev", false);
        var unsure = Browser(on);
        await GoAsync(unsure);
        Assert.Equal(HttpStatusCode.Accepted, (await unsure.PostAsJsonAsync("/api/auth/external/signup", new { name = "Uma", orgName = "Unsure Co", acceptTerms = true })).StatusCode);
        Assert.False(await SignedInAsync(unsure));
        Assert.StartsWith("/app/sign-in?external=unverified", await GoAsync(unsure));
        var link = app.Emails.LastLink("unsure@w13x.dev");
        Assert.Equal(HttpStatusCode.NoContent, (await unsure.PostAsJsonAsync("/api/auth/verify-email", new { userId = link["userId"], token = link["token"] })).StatusCode);
        Assert.True(await SignedInAsync(unsure));
    }

    [Fact]
    public async Task Two_factor_still_asks_for_its_code()
    {
        await app.SignUpAsync("Tess Two", "tess@w13z.dev", "Tess Co");
        await using var on = SwitchedOn();
        (_google.Sub, _google.Email) = ("g-tess", "tess@w13z.dev");
        await using (var scope = on.Services.CreateAsyncScope())
        {
            var users = scope.ServiceProvider.GetRequiredService<UserManager<AppUser>>();
            var tess = (await users.FindByEmailAsync("tess@w13z.dev"))!;
            await users.AddLoginAsync(tess, new UserLoginInfo("Google", "g-tess", "Google"));
            await users.ResetAuthenticatorKeyAsync(tess);
            await users.SetTwoFactorEnabledAsync(tess, true);
        }

        var browser = Browser(on);
        Assert.StartsWith("/app/sign-in?external=code", await GoAsync(browser));
        Assert.False(await SignedInAsync(browser));
    }
}
