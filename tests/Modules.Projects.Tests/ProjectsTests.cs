using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Platform;
using TestSupport;

namespace Modules.Projects.Tests;

public sealed class ProjectsTests(TestApp app) : IClassFixture<TestApp>
{
    [Fact]
    public async Task Anyone_who_can_create_a_project_reads_the_statuses_it_will_start_with()
    {
        var owner = await app.SignUpAsync("Tess Template", "tess@proj.dev", "Template Co");
        var custom = new[] { new { name = "Ideas", category = "ToDo" }, new { name = "Shipped", category = "Done" } };
        Assert.True((await owner.PutAsJsonAsync("/api/org/workflow-templates", new { template = "Generic", statuses = custom })).IsSuccessStatusCode);
        var member = await app.InviteAndJoinAsync(owner, "Mo Member", "mo@proj.dev", OrgRole.Member);

        var templates = await member.GetFromJsonAsync<JsonElement[]>("/api/projects/templates");
        Assert.Equal(["Ideas", "Shipped"], Names("Generic"));
        Assert.Equal(8, Names("Scrum").Length);

        string[] Names(string template) => [.. templates!.Single(t => t.GetProperty("template").GetString() == template)
            .GetProperty("statuses").EnumerateArray().Select(s => s.GetProperty("name").GetString()!)];
    }

    [Fact]
    public async Task Create_project_with_template_statuses_and_creator_as_manager()
    {
        var owner = await app.SignUpAsync("Pia Pm", "pia@proj.dev", "Proj Co");
        var suggestion = await owner.GetFromJsonAsync<JsonElement>("/api/projects/key-suggestion?name=Mobile%20app");
        Assert.Equal("MA", suggestion.GetProperty("key").GetString());

        var id = await TestApp.CreateProjectAsync(owner, "Mobile app", "MA", people: [new { email = "newbie@proj.dev", role = "Developer" }]);

        var project = await owner.GetFromJsonAsync<JsonElement>($"/api/projects/{id}");
        Assert.Equal(["To do", "Reopened", "In progress", "In review", "Ready for QA", "In QA", "Verified", "Done"],
            project.GetProperty("statuses").EnumerateArray().Select(s => s.GetProperty("name").GetString()));
        Assert.Equal("ProjectManager", project.GetProperty("myRole").GetString());

        // The emailed person gets an org invite; their project seat binds when they join.
        var members = await owner.GetFromJsonAsync<JsonElement[]>($"/api/projects/{id}/members");
        Assert.Contains(members!, m => m.GetProperty("email").GetString() == "newbie@proj.dev" && m.GetProperty("pending").GetBoolean());
        var newbie = await app.AcceptLatestInviteAsync("New Bie", "newbie@proj.dev");
        var mine = await newbie.GetFromJsonAsync<JsonElement>($"/api/projects/{id}");
        Assert.Equal("Developer", mine.GetProperty("myRole").GetString());

        // Suggestions skip keys in use.
        var next = await owner.GetFromJsonAsync<JsonElement>("/api/projects/key-suggestion?name=Mobile%20app");
        Assert.Equal("MA2", next.GetProperty("key").GetString());
    }

    [Fact]
    public async Task Duplicate_key_is_rejected_including_old_keys()
    {
        var owner = await app.SignUpAsync("Kai Key", "kai@keys.dev", "Keys Co");
        var id = await TestApp.CreateProjectAsync(owner, "Payments", "PAY");

        var dup = await owner.PostAsJsonAsync("/api/projects",
            new { template = "Kanban", name = "Payments 2", key = "pay", sprintLengthWeeks = 2, estimates = "PointsOnly", visibility = "Org" });
        Assert.Equal(HttpStatusCode.Conflict, dup.StatusCode);

        // Rename PAY → PMT; PAY stays reserved so old links keep working.
        var rename = await owner.PutAsJsonAsync($"/api/projects/{id}",
            new { name = "Payments", key = "PMT", sprintLengthWeeks = 2, estimates = "PointsOnly", visibility = "Org" });
        Assert.Equal(HttpStatusCode.NoContent, rename.StatusCode);
        var reuse = await owner.PostAsJsonAsync("/api/projects",
            new { template = "Blank", name = "Other", key = "PAY", sprintLengthWeeks = 2, estimates = "PointsOnly", visibility = "Org" });
        Assert.Equal(HttpStatusCode.Conflict, reuse.StatusCode);
    }
}
