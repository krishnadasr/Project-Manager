using System.Net.Http.Json;
using System.Text.Json;
using TestSupport;

namespace Modules.Tickets.Tests;

/// <summary>Milestone 1: ticket numbers are per project and survive a project's key in other orgs.</summary>
public sealed class NumberingTests(TestApp app) : IClassFixture<TestApp>
{
    [Fact]
    public async Task Each_project_counts_from_one_even_with_the_same_key_in_another_org()
    {
        var a = await app.SignUpAsync("Nia A", "nia@num.dev", "Num A");
        var b = await app.SignUpAsync("Ned B", "ned@num.dev", "Num B");
        var a1 = await TestApp.CreateProjectAsync(a, "One", "ONE");
        var a2 = await TestApp.CreateProjectAsync(a, "Two", "TWO");
        var b1 = await TestApp.CreateProjectAsync(b, "One", "ONE");

        async Task<string> Key(HttpClient c, Guid p) =>
            (await (await c.PostAsJsonAsync($"/api/projects/{p}/tickets", new { type = "Task", title = "x" })).Content.ReadFromJsonAsync<JsonElement>())
            .GetProperty("key").GetString()!;

        Assert.Equal(["ONE-1", "ONE-2", "TWO-1", "ONE-1"], [await Key(a, a1), await Key(a, a1), await Key(a, a2), await Key(b, b1)]);
    }
}
