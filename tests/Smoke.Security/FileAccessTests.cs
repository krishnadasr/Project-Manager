using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Platform;
using TestSupport;

namespace Smoke.Security;

/// <summary>Week 4: file links are only signed after a server-side permission check, and never across orgs.</summary>
public sealed class FileAccessTests(TestApp app) : IClassFixture<TestApp>
{
    [Fact]
    public async Task User_of_org_B_gets_404_and_no_read_link_for_org_A_file()
    {
        var a = await app.SignUpAsync("Ann Fa", "ann@fa.dev", "Files A");
        var b = await app.SignUpAsync("Ben Fb", "ben@fb.dev", "Files B");
        var aProject = await TestApp.CreateProjectAsync(a, "A files", "AF");
        var bProject = await TestApp.CreateProjectAsync(b, "B files", "BF");
        var upload = await (await a.PostAsJsonAsync($"/api/projects/{aProject}/drive/uploads", new { name = "secret.pdf", size = 1000 })).Content.ReadFromJsonAsync<JsonElement>();
        app.Blobs.Put(new Uri(upload.GetProperty("uploadUrl").GetString()!), 1000);
        var fileId = upload.GetProperty("fileId").GetGuid();
        Assert.Equal(HttpStatusCode.OK, (await a.PostAsync($"/api/projects/{aProject}/drive/files/{fileId}/confirm", null)).StatusCode);
        var linksBefore = app.Blobs.ReadLinks.Count;

        Assert.Equal(HttpStatusCode.NotFound, (await b.GetAsync($"/api/projects/{aProject}/drive/files/{fileId}/content")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await b.GetAsync($"/api/projects/{bProject}/drive/files/{fileId}/content")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await b.GetAsync($"/api/projects/{aProject}/drive")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await b.DeleteAsync($"/api/projects/{bProject}/drive/files/{fileId}?confirm=true")).StatusCode);
        Assert.Equal(linksBefore, app.Blobs.ReadLinks.Count);
    }

    [Fact]
    public async Task Viewer_gets_403_for_an_upload_link_but_can_open_the_Drive()
    {
        var owner = await app.SignUpAsync("Ola Fo", "ola@fv.dev", "Files Viewer");
        var projectId = await TestApp.CreateProjectAsync(owner, "Viewed", "VW");
        var viewer = await app.InviteAndJoinAsync(owner, "Vic Viewer", "vic@fv.dev", OrgRole.Member);
        await owner.PostAsJsonAsync($"/api/projects/{projectId}/members", new { email = "vic@fv.dev", role = "Viewer" });

        Assert.Equal(HttpStatusCode.Forbidden, (await viewer.PostAsJsonAsync($"/api/projects/{projectId}/drive/uploads", new { name = "a.png", size = 10 })).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await viewer.PostAsJsonAsync($"/api/projects/{projectId}/drive/folders", new { name = "Mine" })).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await viewer.GetAsync($"/api/projects/{projectId}/drive")).StatusCode);
    }
}
