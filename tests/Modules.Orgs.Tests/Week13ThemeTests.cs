using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Orgs.Domain;
using TestSupport;

namespace Modules.Orgs.Tests;

/// <summary>Week 13 task 3: org themes and the contrast rule (FR-18).</summary>
public sealed class Week13ThemeTests(TestApp app) : IClassFixture<TestApp>
{
    private static readonly ThemeColors Dark = new("#9db8e6", "#e6c99a", "#0a0a0b", "#ededef");

    private static object Theme(string accent = "#7a5c2e", string text = "#0f1b33", string preset = "custom") => new
    {
        preset, mode = "Dark", glassCards = 20, glassButtons = 0, corners = "Round", font = "Manrope",
        light = new ThemeColors("#1B2F5C", accent, "#FAF6EF", text), dark = Dark,
    };

    [Theory]
    [InlineData("#1B2F5C", "#FAF6EF", 12.12)]
    [InlineData("#C9A36B", "#FAF6EF", 2.18)]
    [InlineData("#9DB8E6", "#0A0A0B", 9.83)]
    public void Contrast_follows_wcag(string a, string b, double expected)
    {
        Assert.Equal(expected, Math.Floor(ThemeRules.Contrast(a, b) * 100) / 100, 2);
        Assert.Equal(ThemeRules.Contrast(a, b), ThemeRules.Contrast(b, a));
    }

    [Fact]
    public async Task A_readable_theme_is_saved_for_everyone_and_an_unreadable_one_is_refused_by_name()
    {
        var owner = await app.SignUpAsync("Tia Theme", "tia@w13t.dev", "Theme Co");
        var member = await app.InviteAndJoinAsync(owner, "Max Member", "max@w13t.dev", Platform.OrgRole.Member);
        Assert.Equal(JsonValueKind.Null, (await owner.GetFromJsonAsync<JsonElement>("/api/auth/me")).GetProperty("theme").ValueKind);

        Assert.Equal(HttpStatusCode.NoContent, (await owner.PutAsJsonAsync("/api/org/theme", Theme())).StatusCode);
        var seen = (await member.GetFromJsonAsync<JsonElement>("/api/auth/me")).GetProperty("theme");
        Assert.Equal("#1B2F5C", seen.GetProperty("light").GetProperty("primary").GetString());
        Assert.Equal(20, seen.GetProperty("glassCards").GetInt32());

        var sand = await owner.PutAsJsonAsync("/api/org/theme", Theme(accent: "#C9A36B"));
        Assert.Equal(HttpStatusCode.BadRequest, sand.StatusCode);
        Assert.Contains("Accent colour on background (light) is 2.18:1 and needs 3:1", await sand.Content.ReadAsStringAsync());
        Assert.Equal(HttpStatusCode.BadRequest, (await owner.PutAsJsonAsync("/api/org/theme", Theme(text: "red;}body{"))).StatusCode);

        // A preset keeps the mode and the glass, and drops everything only a custom theme has.
        Assert.Equal(HttpStatusCode.NoContent, (await owner.PutAsJsonAsync("/api/org/theme", Theme(preset: "forest"))).StatusCode);
        seen = (await member.GetFromJsonAsync<JsonElement>("/api/auth/me")).GetProperty("theme");
        Assert.Equal(("forest", "Dark", "System", JsonValueKind.Null),
            (seen.GetProperty("preset").GetString(), seen.GetProperty("mode").GetString(), seen.GetProperty("font").GetString(), seen.GetProperty("light").ValueKind));
    }
}
