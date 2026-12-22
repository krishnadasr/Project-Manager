using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using TestSupport;

namespace Modules.Files.Tests;

/// <summary>Week 11 required test: attach from Drive (FR-17.5) links the same file, no copy.</summary>
public sealed class Week11AttachFromDriveTests(TestApp app) : IClassFixture<TestApp>
{
    [Fact]
    public async Task Main_one_Drive_file_on_PRJ_1_and_PRJ_2_is_one_blob_used_in_2_and_removing_from_PRJ_1_leaves_1()
    {
        var owner = await app.SignUpAsync("Dee Drive", "dee@drive11.dev", "Drive 11");
        var projectId = await TestApp.CreateProjectAsync(owner, "Project", "PRJ");
        var t1 = await TicketAsync(owner, projectId);
        var t2 = await TicketAsync(owner, projectId);
        var upload = await (await owner.PostAsJsonAsync($"/api/projects/{projectId}/drive/uploads", new { name = "spec.pdf", size = 1024 })).Content.ReadFromJsonAsync<JsonElement>();
        app.Blobs.Put(new Uri(upload.GetProperty("uploadUrl").GetString()!), 1024);
        var fileId = upload.GetProperty("fileId").GetGuid();
        Assert.Equal(HttpStatusCode.OK, (await owner.PostAsync($"/api/projects/{projectId}/drive/files/{fileId}/confirm", null)).StatusCode);
        var blobs = app.Blobs.Count;

        foreach (var t in new[] { t1, t2, t2 }) // the second PRJ-2 link is a no-op
        {
            Assert.Equal(HttpStatusCode.OK, (await owner.PostAsJsonAsync($"/api/projects/{projectId}/tickets/{t}/attachments/from-drive", new { fileId })).StatusCode);
        }

        Assert.Equal(blobs, app.Blobs.Count);
        Assert.Equal(["PRJ-1", "PRJ-2"], await UsedInAsync(owner, projectId));
        Assert.Equal(fileId, Assert.Single((await owner.GetFromJsonAsync<JsonElement[]>($"/api/projects/{projectId}/tickets/{t2}/attachments"))!).GetProperty("file").GetProperty("id").GetGuid());

        Assert.Equal(HttpStatusCode.NoContent, (await owner.DeleteAsync($"/api/projects/{projectId}/tickets/{t1}/attachments/{fileId}")).StatusCode);
        Assert.Equal(["PRJ-2"], await UsedInAsync(owner, projectId));

        Assert.Equal(HttpStatusCode.NoContent, (await owner.DeleteAsync($"/api/projects/{projectId}/tickets/{t2}/attachments/{fileId}")).StatusCode);
        Assert.Empty(await UsedInAsync(owner, projectId)); // a Drive file stays in its folder (not trashed) when its last link goes
    }

    private static async Task<List<string>> UsedInAsync(HttpClient client, Guid projectId)
    {
        var drive = await client.GetFromJsonAsync<JsonElement>($"/api/projects/{projectId}/drive");
        var file = Assert.Single(drive.GetProperty("files").EnumerateArray());
        return [.. file.GetProperty("usedIn").EnumerateArray().Select(u => u.GetProperty("key").GetString()!).Order()];
    }

    private static async Task<Guid> TicketAsync(HttpClient client, Guid projectId)
    {
        var res = await client.PostAsJsonAsync($"/api/projects/{projectId}/tickets", new { type = "Task", title = "Work" });
        Assert.Equal(HttpStatusCode.Created, res.StatusCode);
        return (await res.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("id").GetGuid();
    }
}
