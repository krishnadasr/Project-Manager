using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Comments.Infrastructure;
using Files.Infrastructure;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Projects.Infrastructure;
using Tickets.Infrastructure;
using TestSupport;

namespace Modules.Projects.Tests;

/// <summary>Milestone 2 (DECISIONS week-5 #17): deleting a project for good leaves no row or blob of it in any module.</summary>
public sealed class ProjectDeleteCascadeTests(TestApp app) : IClassFixture<TestApp>
{
    [Fact]
    public async Task Delete_for_good_removes_every_row_and_blob_of_the_project()
    {
        var owner = await app.SignUpAsync("Del Owner", "del@cascade.dev", "Cascade Co");
        var projectId = await TestApp.CreateProjectAsync(owner, "Doomed", "DMD");
        var keep = await TestApp.CreateProjectAsync(owner, "Kept", "KPT");
        var ticket = await (await owner.PostAsJsonAsync($"/api/projects/{projectId}/tickets", new { type = "Task", title = "Bye" })).Content.ReadFromJsonAsync<JsonElement>();
        var ticketId = ticket.GetProperty("id").GetGuid();
        await owner.PostAsJsonAsync($"/api/projects/{keep}/tickets", new { type = "Task", title = "Stay" });
        var sprint = await (await owner.PostAsJsonAsync($"/api/projects/{projectId}/sprints", new { })).Content.ReadFromJsonAsync<JsonElement>();
        await owner.PostAsync($"/api/projects/{projectId}/sprints/{sprint.GetProperty("id")}/start", null);
        await owner.PostAsJsonAsync($"/api/projects/{projectId}/fields", new { name = "Env", type = "Text", required = false });
        await owner.PostAsJsonAsync($"/api/projects/{projectId}/labels", new { name = "payments" });
        await owner.PostAsJsonAsync($"/api/tickets/{ticketId}/comments", new { body = "Last words" });
        await owner.PostAsJsonAsync($"/api/tickets/{ticketId}/time", new { minutes = 30, day = DateOnly.FromDateTime(DateTime.UtcNow), note = "x" });
        await owner.PostAsync($"/api/tickets/{ticketId}/timer", null);
        await owner.GetAsync($"/api/projects/{projectId}/health");
        var upload = await (await owner.PostAsJsonAsync($"/api/projects/{projectId}/drive/uploads", new { name = "a.pdf", size = 10, ticketId })).Content.ReadFromJsonAsync<JsonElement>();
        app.Blobs.Put(new Uri(upload.GetProperty("uploadUrl").GetString()!), 10);
        await owner.PostAsync($"/api/projects/{projectId}/drive/files/{upload.GetProperty("fileId")}/confirm", null);
        await app.DrainOutboxAsync();
        Assert.True(await CountAsync(projectId) > 9);

        Assert.Equal(HttpStatusCode.NoContent, (await owner.PostAsJsonAsync($"/api/projects/{projectId}/archive", new { confirmKey = "DMD" })).StatusCode);
        await using (var scope = app.Services.CreateAsyncScope())
        {
            await scope.ServiceProvider.GetRequiredService<ProjectsDbContext>().Projects.IgnoreQueryFilters().Where(p => p.Id == projectId)
                .ExecuteUpdateAsync(s => s.SetProperty(p => p.ArchivedAt, DateTimeOffset.UtcNow.AddDays(-31)));
        }

        Assert.Equal(HttpStatusCode.NoContent, (await owner.DeleteAsync($"/api/projects/{projectId}")).StatusCode);
        await app.DrainOutboxAsync();

        Assert.Equal(0, await CountAsync(projectId));
        Assert.Equal(0, app.Blobs.Count);
        Assert.Single((await owner.GetFromJsonAsync<JsonElement[]>($"/api/projects/{keep}/tickets"))!);
    }

    /// <summary>Rows of the project in every module (filters off).</summary>
    private async Task<int> CountAsync(Guid projectId)
    {
        await using var scope = app.Services.CreateAsyncScope();
        var p = scope.ServiceProvider.GetRequiredService<ProjectsDbContext>();
        var t = scope.ServiceProvider.GetRequiredService<TicketsDbContext>();
        var c = scope.ServiceProvider.GetRequiredService<CommentsDbContext>();
        var f = scope.ServiceProvider.GetRequiredService<FilesDbContext>();
        var sprints = t.Sprints.IgnoreQueryFilters().Where(s => s.ProjectId == projectId).Select(s => s.Id);
        return await p.Projects.IgnoreQueryFilters().CountAsync(x => x.Id == projectId)
            + await p.Members.IgnoreQueryFilters().CountAsync(x => x.ProjectId == projectId)
            + await p.Statuses.IgnoreQueryFilters().CountAsync(x => x.ProjectId == projectId)
            + await p.Keys.IgnoreQueryFilters().CountAsync(x => x.ProjectId == projectId)
            + await p.Stars.IgnoreQueryFilters().CountAsync(x => x.ProjectId == projectId)
            + await p.CustomFields.IgnoreQueryFilters().CountAsync(x => x.ProjectId == projectId)
            + await t.Tickets.IgnoreQueryFilters().CountAsync(x => x.ProjectId == projectId)
            + await t.Labels.IgnoreQueryFilters().CountAsync(x => x.ProjectId == projectId)
            + await t.Counters.IgnoreQueryFilters().CountAsync(x => x.ProjectId == projectId)
            + await t.SprintDays.IgnoreQueryFilters().CountAsync(x => sprints.Contains(x.SprintId))
            + await sprints.CountAsync()
            + await t.ProjectHealth.IgnoreQueryFilters().CountAsync(x => x.ProjectId == projectId)
            + await t.TimeEntries.IgnoreQueryFilters().CountAsync(x => x.ProjectId == projectId)
            + await t.Timers.IgnoreQueryFilters().CountAsync(x => x.ProjectId == projectId)
            + await c.Comments.IgnoreQueryFilters().CountAsync(x => x.ProjectId == projectId)
            + await f.Files.IgnoreQueryFilters().CountAsync(x => x.ProjectId == projectId)
            + await f.Folders.IgnoreQueryFilters().CountAsync(x => x.ProjectId == projectId)
            + await f.Links.IgnoreQueryFilters().CountAsync(x => x.ProjectId == projectId);
    }
}
