using System.Net;
using TestSupport;

namespace Smoke.Security;

/// <summary>Week 7: the app moved under /app. Old links redirect; app pages are noindex; public paths never reach files outside wwwroot.</summary>
public sealed class MarketingRoutesTests(TestApp app) : IClassFixture<TestApp>
{
    [Theory]
    [InlineData("/board/123", "/app/board/123")]
    [InlineData("/tickets/ACME-7?tab=time", "/app/tickets/ACME-7?tab=time")]
    [InlineData("/accept-invite?token=abc", "/app/accept-invite?token=abc")]
    public async Task Old_app_url_answers_301_to_its_place_under_app(string from, string to)
    {
        var res = await app.Client().GetAsync(from);

        Assert.Equal(HttpStatusCode.MovedPermanently, res.StatusCode);
        Assert.Equal(to, res.Headers.Location?.OriginalString);
    }

    [Theory]
    [InlineData("/pricing")]
    [InlineData("/app/board/123")]
    [InlineData("/api/health")]
    public async Task Public_app_and_api_paths_are_not_redirected(string path)
    {
        var res = await app.Client().GetAsync(path);

        Assert.NotEqual(HttpStatusCode.MovedPermanently, res.StatusCode);
    }

    [Fact]
    public async Task App_pages_say_noindex_and_marketing_pages_do_not()
    {
        var appPage = await app.Client().GetAsync("/app/board/123");
        var api = await app.Client().GetAsync("/api/health");

        Assert.Contains("noindex", string.Join(",", appPage.Headers.GetValues("X-Robots-Tag")));
        Assert.False(api.Headers.Contains("X-Robots-Tag"));
    }

    [Fact]
    public void Prerendered_page_lookup_stays_inside_wwwroot()
    {
        var root = Directory.CreateTempSubdirectory().FullName;
        Directory.CreateDirectory(Path.Combine(root, "pricing"));
        File.WriteAllText(Path.Combine(root, "pricing", "index.html"), "<h1>Pricing</h1>");
        File.WriteAllText(Path.Combine(root, "index.html"), "<h1>Home</h1>");

        Assert.Equal("/pricing/index.html", Program.PrerenderedPage(root, "/pricing/"));
        Assert.Equal("/index.html", Program.PrerenderedPage(root, "/"));
        Assert.Null(Program.PrerenderedPage(root, "/nope"));
        Assert.Null(Program.PrerenderedPage(root, "/../pricing"));
    }
}
