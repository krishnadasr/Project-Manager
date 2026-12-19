using System.Net;
using System.Net.Http.Json;
using Accounts.Infrastructure;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Platform;
using TestSupport;

namespace Modules.Accounts.Tests;

/// <summary>Week 7: beta waitlist (double opt-in), contact form, and the Terms version stored at sign-up.</summary>
public sealed class MarketingFormsTests(TestApp app) : IClassFixture<TestApp>
{
    private static object Join(string email, string? website = null) => new { email, teamSize = "6–10", role = "Developer", plan = "pro", website };

    private async Task<T> Db<T>(Func<AccountsDbContext, Task<T>> read)
    {
        await using var scope = app.Services.CreateAsyncScope();
        return await read(scope.ServiceProvider.GetRequiredService<AccountsDbContext>());
    }

    [Fact]
    public async Task Waitlist_duplicate_email_keeps_one_row_and_sends_no_second_email_then_confirms()
    {
        var client = app.Client();

        Assert.Equal(HttpStatusCode.Accepted, (await client.PostAsJsonAsync("/api/public/waitlist", Join("Wes@Wait.dev"))).StatusCode);
        Assert.Equal(HttpStatusCode.Accepted, (await client.PostAsJsonAsync("/api/public/waitlist", Join("wes@wait.dev"))).StatusCode);

        Assert.Equal(1, await Db(db => db.Waitlist.CountAsync(w => w.Email == "wes@wait.dev")));
        Assert.Single(app.Emails.To("wes@wait.dev"));
        var token = app.Emails.LastLink("wes@wait.dev")["confirm"];
        Assert.Equal(HttpStatusCode.NoContent, (await client.PostAsJsonAsync("/api/public/waitlist/confirm", new { token })).StatusCode);
        Assert.NotNull(await Db(db => db.Waitlist.Where(w => w.Email == "wes@wait.dev").Select(w => w.ConfirmedAt).SingleAsync()));
        Assert.Equal(HttpStatusCode.BadRequest, (await client.PostAsJsonAsync("/api/public/waitlist/confirm", new { token = "forged" })).StatusCode);
    }

    [Fact]
    public async Task Honeypot_filled_is_silently_dropped_on_waitlist_and_contact()
    {
        var client = app.Client();

        var wait = await client.PostAsJsonAsync("/api/public/waitlist", Join("bot@spam.dev", website: "http://spam.example"));
        var contact = await client.PostAsJsonAsync("/api/public/contact", new { name = "Bot", email = "bot@spam.dev", message = "Buy now", website = "x" });

        Assert.Equal((HttpStatusCode.Accepted, HttpStatusCode.Accepted), (wait.StatusCode, contact.StatusCode));
        Assert.Equal(0, await Db(db => db.Waitlist.CountAsync(w => w.Email == "bot@spam.dev")));
        Assert.Equal(0, await Db(db => db.ContactMessages.CountAsync(c => c.Email == "bot@spam.dev")));
        Assert.Empty(app.Emails.To("bot@spam.dev"));
    }

    [Fact]
    public async Task Contact_message_is_saved_and_emailed_to_the_owner()
    {
        var res = await app.Client().PostAsJsonAsync("/api/public/contact", new { name = "Cara", email = "cara@ask.dev", message = "Do you support Git?" });

        Assert.Equal(HttpStatusCode.Accepted, res.StatusCode);
        Assert.Equal(1, await Db(db => db.ContactMessages.CountAsync(c => c.Email == "cara@ask.dev")));
        Assert.Contains(app.Emails.To(TestApp.OwnerEmail), e => e.Body.Contains("Do you support Git?"));
    }

    [Fact]
    public async Task Sign_up_stores_the_accepted_terms_version()
    {
        await app.SignUpAsync("Tia Terms", "tia@terms.dev", "Terms Co");

        Assert.Equal(Legal.TermsVersion, await Db(db => db.Users.Where(u => u.Email == "tia@terms.dev").Select(u => u.TermsVersion).SingleAsync()));
    }
}
