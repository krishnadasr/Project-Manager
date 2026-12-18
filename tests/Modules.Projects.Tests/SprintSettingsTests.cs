using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using TestSupport;

namespace Modules.Projects.Tests;

/// <summary>Project settings: Sprints and Estimation tabs (FR-3.7, FR-3.8, FR-5.5).</summary>
public sealed class SprintSettingsTests(TestApp app) : IClassFixture<TestApp>
{
    [Fact]
    public async Task Manager_saves_sprint_settings_and_reads_them_back()
    {
        var pm = await app.SignUpAsync("Sid Settings", "sid@sprints.dev", "Sprint Co");
        var id = await TestApp.CreateProjectAsync(pm, "Sprinty", "SPR");

        var save = await pm.PutAsJsonAsync($"/api/projects/{id}/sprint-settings", new
        {
            sprintLengthWeeks = 2, sprintCustomDays = 10, sprintStartDay = "Wednesday",
            workingDays = new[] { "Friday", "Monday", "Tuesday", "Wednesday", "Thursday", "Monday" },
            holidays = new[] { "2027-01-26", "2027-01-01", "2027-01-26" }, sprintNamePattern = "Iteration {n}", carryOver = "NextSprint",
        });
        Assert.Equal(HttpStatusCode.NoContent, save.StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, (await pm.PutAsJsonAsync($"/api/projects/{id}/estimation", new { estimates = "PointsOnly", pointScale = "TShirt" })).StatusCode);

        var p = await pm.GetFromJsonAsync<JsonElement>($"/api/projects/{id}");
        Assert.Equal(10, p.GetProperty("sprintLengthDays").GetInt32());
        Assert.Equal("Wednesday", p.GetProperty("sprintStartDay").GetString());
        Assert.Equal(["Monday", "Tuesday", "Wednesday", "Thursday", "Friday"], p.GetProperty("workingDays").EnumerateArray().Select(d => d.GetString()));
        Assert.Equal(["2027-01-01", "2027-01-26"], p.GetProperty("holidays").EnumerateArray().Select(d => d.GetString()));
        Assert.Equal("Iteration {n}", p.GetProperty("sprintNamePattern").GetString());
        Assert.Equal("NextSprint", p.GetProperty("carryOver").GetString());
        Assert.Equal("PointsOnly", p.GetProperty("estimates").GetString());
        Assert.Equal([1m, 2m, 3m, 5m, 8m], p.GetProperty("pointValues").EnumerateArray().Select(v => v.GetDecimal()));
    }

    [Fact]
    public async Task Settings_without_a_working_day_or_number_in_the_name_are_rejected()
    {
        var pm = await app.SignUpAsync("Nia NoDays", "nia@sprints.dev", "NoDays Co");
        var id = await TestApp.CreateProjectAsync(pm, "Idle", "IDL");

        var noDays = await pm.PutAsJsonAsync($"/api/projects/{id}/sprint-settings", new
        {
            sprintLengthWeeks = 2, sprintStartDay = "Monday", workingDays = Array.Empty<string>(), sprintNamePattern = "Sprint {n}", carryOver = "Ask",
        });
        var noNumber = await pm.PutAsJsonAsync($"/api/projects/{id}/sprint-settings", new
        {
            sprintLengthWeeks = 2, sprintStartDay = "Monday", workingDays = new[] { "Monday" }, sprintNamePattern = "Sprint", carryOver = "Ask",
        });

        Assert.Equal(HttpStatusCode.BadRequest, noDays.StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, noNumber.StatusCode);
        Assert.Equal("Sprint {n}", (await pm.GetFromJsonAsync<JsonElement>($"/api/projects/{id}")).GetProperty("sprintNamePattern").GetString());
    }
}
