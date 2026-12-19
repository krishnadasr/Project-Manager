using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Nodes;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Orgs.Infrastructure;
using Projects.Domain;
using Projects.Infrastructure;
using TestSupport;

namespace Modules.Projects.Tests;

/// <summary>Milestone 2: the deferred Week 5 custom-field cases from TEST-PLAN.md.</summary>
public sealed class CustomFieldsBacklogTests(TestApp app) : IClassFixture<TestApp>
{
    private static readonly Guid Member = Guid.CreateVersion7();

    public static TheoryData<CustomFieldType, string, bool> Values => new()
    {
        { CustomFieldType.Text, "\"hello\"", true },
        { CustomFieldType.Text, $"\"{new string('x', 501)}\"", false },
        { CustomFieldType.Text, "5", false },
        { CustomFieldType.Number, "3.5", true },
        { CustomFieldType.Number, "\"3\"", false },
        { CustomFieldType.Date, "\"2027-01-31\"", true },
        { CustomFieldType.Date, "\"31/01/2027\"", false },
        { CustomFieldType.SingleSelect, "\"Staging\"", true },
        { CustomFieldType.SingleSelect, "\"Moon\"", false },
        { CustomFieldType.MultiSelect, "[\"Staging\",\"Prod\"]", true },
        { CustomFieldType.MultiSelect, "[\"Staging\",\"Moon\"]", false },
        { CustomFieldType.MultiSelect, "\"Staging\"", false },
        { CustomFieldType.User, $"\"{Member}\"", true },
        { CustomFieldType.User, $"\"{Guid.Empty}\"", false },
        { CustomFieldType.Checkbox, "true", true },
        { CustomFieldType.Checkbox, "\"yes\"", false },
    };

    [Theory]
    [MemberData(nameof(Values))]
    public void Each_of_the_7_field_types_accepts_valid_and_refuses_invalid_values(CustomFieldType type, string json, bool ok) =>
        Assert.Equal(ok, CustomFieldRules.Check(type, ["Staging", "Prod"], [Member], JsonNode.Parse(json)) is null);

    [Fact]
    public async Task Free_plan_4th_field_is_402_with_the_upgrade_message_and_Pro_allows_more()
    {
        var (pm, projectId, orgId) = await OrgAsync("free");
        for (var i = 1; i <= 3; i++)
        {
            Assert.Equal(HttpStatusCode.Created, (await AddAsync(pm, projectId, $"F{i}")).StatusCode);
        }

        var fourth = await AddAsync(pm, projectId, "F4");
        Assert.Equal(HttpStatusCode.PaymentRequired, fourth.StatusCode);
        Assert.Contains("Upgrade to Pro", await fourth.Content.ReadAsStringAsync());

        await using (var scope = app.Services.CreateAsyncScope())
        {
            await scope.ServiceProvider.GetRequiredService<OrgsDbContext>().Orgs.IgnoreQueryFilters().Where(o => o.Id == orgId)
                .ExecuteUpdateAsync(s => s.SetProperty(o => o.Plan, "Pro"));
        }

        Assert.Equal(HttpStatusCode.Created, (await AddAsync(pm, projectId, "F4")).StatusCode);
        Assert.Equal(HttpStatusCode.Created, (await AddAsync(pm, projectId, "F5")).StatusCode);
    }

    [Fact]
    public async Task Required_field_missing_on_create_is_400_and_a_person_field_with_a_non_member_is_400()
    {
        var (pm, projectId, _) = await OrgAsync("req");
        var env = await IdAsync(await AddAsync(pm, projectId, "Env", required: true));
        var owner = await IdAsync(await pm.PostAsJsonAsync($"/api/projects/{projectId}/fields", new { name = "Owner", type = "User", required = false }));

        var missing = await pm.PostAsJsonAsync($"/api/projects/{projectId}/tickets", new { type = "Task", title = "No env" });
        Assert.Equal(HttpStatusCode.BadRequest, missing.StatusCode);
        Assert.Contains("Env is required", await missing.Content.ReadAsStringAsync());

        var stranger = await pm.PostAsJsonAsync($"/api/projects/{projectId}/tickets", new
        {
            type = "Task", title = "Stranger", fields = new Dictionary<string, object> { [env.ToString()] = "x", [owner.ToString()] = Guid.CreateVersion7().ToString() },
        });
        Assert.Equal(HttpStatusCode.BadRequest, stranger.StatusCode);
    }

    [Fact]
    public async Task Deleted_field_restored_within_30_days_brings_values_back_and_after_30_days_it_is_gone()
    {
        var (pm, projectId, _) = await OrgAsync("rst");
        var env = await IdAsync(await AddAsync(pm, projectId, "Env"));
        var created = await pm.PostAsJsonAsync($"/api/projects/{projectId}/tickets", new
        {
            type = "Task", title = "Valued", fields = new Dictionary<string, object> { [env.ToString()] = "Staging" },
        });
        var key = (await created.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("key").GetString();

        Assert.Equal(HttpStatusCode.NoContent, (await pm.DeleteAsync($"/api/projects/{projectId}/fields/{env}")).StatusCode);
        Assert.Equal(0, (await pm.GetFromJsonAsync<JsonElement>($"/api/tickets/{key}")).GetProperty("customFields").GetArrayLength());
        Assert.Equal(HttpStatusCode.NoContent, (await pm.PostAsync($"/api/projects/{projectId}/fields/{env}/restore", null)).StatusCode);
        Assert.Equal("Staging", (await pm.GetFromJsonAsync<JsonElement>($"/api/tickets/{key}")).GetProperty("fields").GetProperty(env.ToString()).GetString());

        await pm.DeleteAsync($"/api/projects/{projectId}/fields/{env}");
        await using (var scope = app.Services.CreateAsyncScope())
        {
            await scope.ServiceProvider.GetRequiredService<ProjectsDbContext>().CustomFields.IgnoreQueryFilters().Where(f => f.Id == env)
                .ExecuteUpdateAsync(s => s.SetProperty(f => f.DeletedAt, DateTimeOffset.UtcNow.AddDays(-31)));
        }

        Assert.Empty((await pm.GetFromJsonAsync<JsonElement>($"/api/projects/{projectId}/fields")).GetProperty("fields").EnumerateArray());
        Assert.Equal(HttpStatusCode.NotFound, (await pm.PostAsync($"/api/projects/{projectId}/fields/{env}/restore", null)).StatusCode);
    }

    private async Task<(HttpClient Pm, Guid ProjectId, Guid OrgId)> OrgAsync(string tag)
    {
        var pm = await app.SignUpAsync("Fay Fields", $"fay@{tag}.cf.dev", $"Fields {tag}");
        var projectId = await TestApp.CreateProjectAsync(pm, "Fielded", tag.ToUpperInvariant());
        return (pm, projectId, (await pm.GetFromJsonAsync<JsonElement>("/api/auth/me")).GetProperty("orgId").GetGuid());
    }

    private static Task<HttpResponseMessage> AddAsync(HttpClient pm, Guid projectId, string name, bool required = false) =>
        pm.PostAsJsonAsync($"/api/projects/{projectId}/fields", new { name, type = "Text", required });

    private static async Task<Guid> IdAsync(HttpResponseMessage res)
    {
        Assert.Equal(HttpStatusCode.Created, res.StatusCode);
        return (await res.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("id").GetGuid();
    }
}
