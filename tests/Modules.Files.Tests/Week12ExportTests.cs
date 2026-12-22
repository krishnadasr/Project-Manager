using System.Net;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using TestSupport;

namespace Modules.Files.Tests;

/// <summary>Week 12: project export built by the worker, with formula-safe cells and a 24-hour download.</summary>
public sealed class Week12ExportTests(TestApp app) : IClassFixture<TestApp>
{
    [Fact]
    public async Task Csv_and_json_exports_are_built_in_the_background_emailed_and_expire_after_24_hours()
    {
        var pm = await app.SignUpAsync("Exa Port", "exa@w12.dev", "Export Co");
        var projectId = await TestApp.CreateProjectAsync(pm, "Export", "EX");
        await pm.PostAsJsonAsync($"/api/projects/{projectId}/fields", new { name = "Env", type = "Text", required = false });
        await pm.PostAsJsonAsync($"/api/projects/{projectId}/tickets", new { type = "Task", title = "=HYPERLINK(\"x\")" });
        foreach (var format in new[] { "Csv", "Json" })
        {
            Assert.Equal(HttpStatusCode.Accepted, (await pm.PostAsJsonAsync($"/api/projects/{projectId}/exports", new { format })).StatusCode);
        }

        await app.DrainOutboxAsync();
        Assert.Equal(2, app.Emails.To("exa@w12.dev").Count(e => e.Subject.Contains("export is ready")));
        var list = await pm.GetFromJsonAsync<JsonElement[]>($"/api/projects/{projectId}/exports");
        foreach (var e in list!)
        {
            var link = await pm.GetAsync($"/api/projects/{projectId}/exports/{e.GetProperty("id").GetGuid()}/download");
            Assert.Equal(HttpStatusCode.Redirect, link.StatusCode);
            using var file = new StreamReader(await app.Blobs.OpenReadAsync(link.Headers.Location!.AbsolutePath.TrimStart('/'), default), Encoding.UTF8);
            var text = await file.ReadToEndAsync();
            if (e.GetProperty("format").GetString() == "Csv")
            {
                Assert.Contains(",\"'=HYPERLINK(\"\"x\"\")\",", text);
                Assert.Contains("\"Env\"", text);
            }
            else
            {
                var json = JsonDocument.Parse(text).RootElement;
                Assert.All(new[] { "project", "work", "comments", "drive" }, s => Assert.True(json.TryGetProperty(s, out _), s));
            }
        }

        app.Clock.Now = DateTimeOffset.UtcNow.AddHours(25);
        try
        {
            Assert.Equal(HttpStatusCode.NotFound, (await pm.GetAsync($"/api/projects/{projectId}/exports/{list[0].GetProperty("id").GetGuid()}/download")).StatusCode);
        }
        finally
        {
            app.Clock.Now = null;
        }
    }
}
