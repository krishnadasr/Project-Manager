using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Projects.Infrastructure;
using TestSupport;

namespace Modules.Tickets.Tests;

/// <summary>Project labels (add, rename, merge, delete) and filters over several projects.</summary>
public sealed class LabelsAndFiltersTests(TestApp app) : IClassFixture<TestApp>
{
    [Fact]
    public async Task Renaming_or_deleting_a_label_in_use_changes_its_tickets_and_filters_and_keeps_the_old_one_in_the_history()
    {
        var pm = await app.SignUpAsync("Lea Label", "lea@lab.dev", "Labels");
        var prj = await TestApp.CreateProjectAsync(pm, "Shop", "SHP");
        var other = await TestApp.CreateProjectAsync(pm, "Other", "OTH");
        var labels = $"/api/projects/{prj}/labels";
        var a = await TicketAsync(pm, prj, "A", ["Payments", "ios"]); // free text, never added in settings
        var b = await TicketAsync(pm, prj, "B", ["payments", "billing"]);
        await TicketAsync(pm, other, "C", ["payments"]);
        Assert.Equal(HttpStatusCode.NoContent, (await pm.PostAsJsonAsync(labels, new { name = " Backend " })).StatusCode);
        Assert.Equal("backend:0 billing:1 ios:1 payments:2", await ListAsync(pm, prj));
        Assert.Equal(HttpStatusCode.BadRequest, (await pm.PostAsJsonAsync(labels, new { name = "PAYMENTS" })).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await pm.PostAsJsonAsync(labels, new { name = "a, b" })).StatusCode);
        var view = await SaveAsync(pm, prj, new { name = "Pay", kind = "filter", query = "sprint=all&label=payments" });
        var both = await SaveAsync(pm, prj, new { name = "Pay both", kind = "filter", query = "sprint=all&label=payments", projectIds = new[] { other } });

        // Rename onto a label that exists: merged, no double label on the ticket that had both.
        Assert.Equal(HttpStatusCode.NoContent, (await pm.PutAsJsonAsync(labels, new { name = "payments", to = "Billing" })).StatusCode);
        Assert.Equal("backend:0 billing:2 ios:1", await ListAsync(pm, prj));
        Assert.Equal(["billing", "ios"], await LabelsAsync(pm, "SHP-1"));
        Assert.Equal(["billing"], await LabelsAsync(pm, "SHP-2"));
        Assert.Equal(["payments"], await LabelsAsync(pm, "OTH-1")); // another project keeps its own label
        Assert.Equal(["SHP-1", "SHP-2"], await KeysAsync(pm, $"/api/views/{view}/tickets"));
        Assert.Equal(["OTH-1", "SHP-1", "SHP-2"], await KeysAsync(pm, $"/api/views/{both}/tickets"));
        Assert.Contains("payments, ios", await pm.GetStringAsync($"/api/tickets/{a}/activity"));

        Assert.Equal(HttpStatusCode.NoContent, (await pm.DeleteAsync($"{labels}?name=ios&replaceWith=backend")).StatusCode);
        Assert.Equal(["billing", "backend"], await LabelsAsync(pm, "SHP-1"));
        Assert.Equal(HttpStatusCode.NoContent, (await pm.DeleteAsync($"{labels}?name=billing")).StatusCode);
        Assert.Equal("backend:1", await ListAsync(pm, prj));
        Assert.Contains("\"billing\"", await pm.GetStringAsync($"/api/tickets/{b}/activity"));
        Assert.Empty(await KeysAsync(pm, $"/api/views/{view}/tickets")); // a deleted label never widens the filter
        Assert.Equal(HttpStatusCode.NotFound, (await pm.DeleteAsync($"{labels}?name=billing")).StatusCode);
    }

    [Fact]
    public async Task A_filter_over_two_projects_reads_status_categories_and_the_active_sprint_and_survives_a_deleted_project()
    {
        var pm = await app.SignUpAsync("Fay Filter", "fay@fil.dev", "Filters");
        var one = await TestApp.CreateProjectAsync(pm, "One", "ONE");
        var two = await TestApp.CreateProjectAsync(pm, "Two", "TWO");
        var started = await TicketAsync(pm, one, "Started");
        await TicketAsync(pm, one, "Waiting");
        await TicketAsync(pm, two, "Other");
        var doing = (await pm.GetFromJsonAsync<JsonElement>($"/api/projects/{one}")).GetProperty("statuses").EnumerateArray().First(s => s.GetProperty("category").GetString() == "InProgress").GetProperty("id").GetGuid();
        Assert.Equal(HttpStatusCode.NoContent, (await pm.PatchAsJsonAsync($"/api/tickets/{started}", new { statusId = doing })).StatusCode);
        var scope = $"/api/views/preview?project={one}&project={two}";

        Assert.Equal(["ONE-1"], await KeysAsync(pm, $"{scope}&sprint=all&status=InProgress"));
        Assert.Equal(["ONE-2", "TWO-1"], await KeysAsync(pm, $"{scope}&sprint=all&status=ToDo&status=Done"));

        var sprint = (await (await pm.PostAsJsonAsync($"/api/projects/{one}/sprints", new { })).Content.ReadFromJsonAsync<JsonElement>()).GetProperty("id").GetGuid();
        await pm.PatchAsJsonAsync($"/api/tickets/{started}", new { sprintId = sprint });
        var start = await pm.PostAsJsonAsync($"/api/projects/{one}/sprints/{sprint}/start", new { });
        Assert.True(start.IsSuccessStatusCode, await start.Content.ReadAsStringAsync());
        Assert.Equal(["ONE-1"], await KeysAsync(pm, $"{scope}&sprint=active"));
        Assert.Equal(["ONE-1", "TWO-1"], await KeysAsync(pm, scope)); // no sprint given: the board's default, per project

        var id = await SaveAsync(pm, one, new { name = "Both", kind = "filter", query = "sprint=all", projectIds = new[] { two } });
        Assert.Equal(HttpStatusCode.NoContent, (await pm.PostAsJsonAsync($"/api/projects/{one}/archive", new { confirmKey = "ONE" })).StatusCode);
        await using (var scoped = app.Services.CreateAsyncScope())
        {
            await scoped.ServiceProvider.GetRequiredService<ProjectsDbContext>().Projects.IgnoreQueryFilters().Where(p => p.Id == one)
                .ExecuteUpdateAsync(s => s.SetProperty(p => p.ArchivedAt, DateTimeOffset.UtcNow.AddDays(-31)));
        }

        Assert.Equal(HttpStatusCode.NoContent, (await pm.DeleteAsync($"/api/projects/{one}")).StatusCode);
        await app.DrainOutboxAsync();
        Assert.Equal(["TWO-1"], await KeysAsync(pm, $"/api/views/{id}/tickets"));
    }

    private static async Task<string> ListAsync(HttpClient client, Guid projectId) =>
        string.Join(' ', (await client.GetFromJsonAsync<JsonElement[]>($"/api/projects/{projectId}/labels"))!.Select(l => $"{l.GetProperty("name").GetString()}:{l.GetProperty("tickets").GetInt32()}"));

    private static async Task<string[]> LabelsAsync(HttpClient client, string key) =>
        [.. (await client.GetFromJsonAsync<JsonElement>($"/api/tickets/{key}")).GetProperty("labels").EnumerateArray().Select(l => l.GetString()!)];

    private static async Task<string[]> KeysAsync(HttpClient client, string url) =>
        [.. (await client.GetFromJsonAsync<JsonElement>(url)).GetProperty("tickets").EnumerateArray().Select(t => t.GetProperty("key").GetString()!).Order()];

    private static async Task<Guid> SaveAsync(HttpClient client, Guid projectId, object body)
    {
        var res = await client.PostAsJsonAsync($"/api/projects/{projectId}/views", body);
        Assert.True(res.IsSuccessStatusCode, await res.Content.ReadAsStringAsync());
        return (await res.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("id").GetGuid();
    }

    private static async Task<Guid> TicketAsync(HttpClient client, Guid projectId, string title, string[]? labels = null)
    {
        var res = await client.PostAsJsonAsync($"/api/projects/{projectId}/tickets", new { type = "Task", title, labels });
        Assert.Equal(HttpStatusCode.Created, res.StatusCode);
        return (await res.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("id").GetGuid();
    }
}
