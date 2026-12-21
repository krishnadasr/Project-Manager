using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using TestSupport;

namespace Modules.Tickets.Tests;

/// <summary>Week 10 Task 0.3: canvas alignments (TC ids + last result, Finish run, tests passed per release).</summary>
public sealed class Week10QaAlignmentTests(TestApp app) : IClassFixture<TestApp>
{
    [Fact]
    public async Task Cases_get_TC_numbers_and_last_result_and_the_release_shows_tests_passed()
    {
        var (pm, qa, projectId, release) = await SetUpAsync("q10a");
        await Id(await pm.PostAsJsonAsync($"{qa}/cases", Case("Login")));
        await Id(await pm.PostAsJsonAsync($"{qa}/cases", Case("Logout")));
        var run = await Id(await pm.PostAsJsonAsync($"{qa}/runs", new { name = "RC1", milestoneId = release }));
        var results = (await pm.GetFromJsonAsync<JsonElement>($"{qa}/runs/{run}")).GetProperty("results").EnumerateArray().ToList();
        var login = results.Single(r => r.GetProperty("title").GetString() == "Login").GetProperty("id").GetGuid();
        Assert.Equal(HttpStatusCode.NoContent, (await pm.PutAsJsonAsync($"{qa}/runs/{run}/results/{login}", new { status = "Failed" })).StatusCode);

        var cases = (await pm.GetFromJsonAsync<JsonElement[]>($"{qa}/cases"))!;
        Assert.Equal([1, 2], cases.Select(c => c.GetProperty("number").GetInt32()));
        Assert.Equal("Failed", cases[0].GetProperty("lastResult").GetString());
        Assert.Equal(JsonValueKind.Null, cases[1].GetProperty("lastResult").ValueKind); // never run

        var listed = (await pm.GetFromJsonAsync<JsonElement[]>($"/api/projects/{projectId}/milestones"))!.Single();
        Assert.Equal(0m, listed.GetProperty("testsPassed").GetDecimal()); // 0 passed of 2 (not run counts)
    }

    [Fact]
    public async Task A_finished_run_locks_its_results()
    {
        var (pm, qa, _, _) = await SetUpAsync("q10b");
        await Id(await pm.PostAsJsonAsync($"{qa}/cases", Case("Login")));
        var run = await Id(await pm.PostAsJsonAsync($"{qa}/runs", new { name = "RC1" }));
        var result = (await pm.GetFromJsonAsync<JsonElement>($"{qa}/runs/{run}")).GetProperty("results")[0].GetProperty("id").GetGuid();

        Assert.Equal(HttpStatusCode.NoContent, (await pm.PostAsync($"{qa}/runs/{run}/finish", null)).StatusCode);

        Assert.Equal(HttpStatusCode.Conflict, (await pm.PutAsJsonAsync($"{qa}/runs/{run}/results/{result}", new { status = "Passed" })).StatusCode);
        var shown = await pm.GetFromJsonAsync<JsonElement>($"{qa}/runs/{run}");
        Assert.NotEqual(JsonValueKind.Null, shown.GetProperty("finishedAt").ValueKind);
        Assert.Equal("NotRun", shown.GetProperty("results")[0].GetProperty("status").GetString());
    }

    private async Task<(HttpClient Pm, string Qa, Guid ProjectId, Guid Release)> SetUpAsync(string tag)
    {
        var pm = await app.SignUpAsync("Qa Pm", $"pm@{tag}.dev", $"QA {tag}");
        var projectId = await TestApp.CreateProjectAsync(pm, "Shop", tag.ToUpperInvariant());
        var release = await Id(await pm.PostAsJsonAsync($"/api/projects/{projectId}/milestones", new { name = "v1.0", type = "Release" }));
        return (pm, $"/api/projects/{projectId}/qa", projectId, release);
    }

    private static object Case(string title) => new { title, steps = new[] { "Do it" }, expected = "Works", priority = "High" };

    private static async Task<Guid> Id(HttpResponseMessage res)
    {
        Assert.True(res.IsSuccessStatusCode, await res.Content.ReadAsStringAsync());
        return (await res.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("id").GetGuid();
    }
}
