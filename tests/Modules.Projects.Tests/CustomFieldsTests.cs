using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using TestSupport;

namespace Modules.Projects.Tests;

/// <summary>Week 5 Task 3: custom fields are stored on the ticket and checked on the server. The rest are in TEST-PLAN.md.</summary>
public sealed class CustomFieldsTests(TestApp app) : IClassFixture<TestApp>
{
    [Fact]
    public async Task Main_a_bug_saves_its_select_and_text_fields_and_shows_them()
    {
        var pm = await app.SignUpAsync("Fay Fields", "fay@fields.dev", "Fields Co");
        var projectId = await TestApp.CreateProjectAsync(pm, "Fielded", "FLD");
        var env = await AddAsync(pm, projectId, new { name = "Environment", type = "SingleSelect", required = true, appliesTo = new[] { "Bug" }, options = new[] { "Staging", "Production" } });
        var customer = await AddAsync(pm, projectId, new { name = "Customer", type = "Text", required = false, appliesTo = Array.Empty<string>() });

        var res = await pm.PostAsJsonAsync($"/api/projects/{projectId}/tickets", new
        {
            type = "Bug", title = "Checkout fails",
            fields = new Dictionary<string, object> { [env.ToString()] = "Production", [customer.ToString()] = "Acme" },
        });
        Assert.Equal(HttpStatusCode.Created, res.StatusCode);
        var key = (await res.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("key").GetString();

        var ticket = await pm.GetFromJsonAsync<JsonElement>($"/api/tickets/{key}");
        Assert.Equal("Production", ticket.GetProperty("fields").GetProperty(env.ToString()).GetString());
        Assert.Equal("Acme", ticket.GetProperty("fields").GetProperty(customer.ToString()).GetString());
        Assert.Equal(2, ticket.GetProperty("customFields").GetArrayLength());

        // A task doesn't get the Bug-only required field.
        Assert.Equal(HttpStatusCode.Created, (await pm.PostAsJsonAsync($"/api/projects/{projectId}/tickets", new { type = "Task", title = "Plain" })).StatusCode);
    }

    [Fact]
    public async Task Edge_a_value_that_is_not_an_option_is_400_and_nothing_is_saved()
    {
        var pm = await app.SignUpAsync("Gus Guard", "gus@fields.dev", "Guard Co");
        var projectId = await TestApp.CreateProjectAsync(pm, "Guarded", "GRD");
        var env = await AddAsync(pm, projectId, new { name = "Environment", type = "SingleSelect", required = false, options = new[] { "Staging" } });

        var res = await pm.PostAsJsonAsync($"/api/projects/{projectId}/tickets", new
        {
            type = "Task", title = "Sneaky", fields = new Dictionary<string, object> { [env.ToString()] = "Moon" },
        });

        Assert.Equal(HttpStatusCode.BadRequest, res.StatusCode);
        Assert.Contains("Environment", await res.Content.ReadAsStringAsync());
        Assert.Empty(await pm.GetFromJsonAsync<JsonElement[]>($"/api/projects/{projectId}/tickets") ?? []);
    }

    private static async Task<Guid> AddAsync(HttpClient pm, Guid projectId, object field)
    {
        var res = await pm.PostAsJsonAsync($"/api/projects/{projectId}/fields", field);
        Assert.Equal(HttpStatusCode.Created, res.StatusCode);
        return (await res.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("id").GetGuid();
    }
}
