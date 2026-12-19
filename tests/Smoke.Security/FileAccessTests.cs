using Microsoft.Extensions.Configuration;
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

    [Fact]
    public async Task Team_Lead_deletes_a_Developer_file_but_a_Developer_gets_403_on_someone_else_file()
    {
        var owner = await app.SignUpAsync("Ola Fd", "ola@fd.dev", "Files Delete");
        var projectId = await TestApp.CreateProjectAsync(owner, "Deletes", "DL");
        var lead = await app.InviteAndJoinAsync(owner, "Lea Lead", "lea@fd.dev", OrgRole.Member);
        var dev = await app.InviteAndJoinAsync(owner, "Dev One", "dev1@fd.dev", OrgRole.Member);
        var dev2 = await app.InviteAndJoinAsync(owner, "Dev Two", "dev2@fd.dev", OrgRole.Member);
        await owner.PostAsJsonAsync($"/api/projects/{projectId}/members", new { email = "lea@fd.dev", role = "TeamLead" });
        await owner.PostAsJsonAsync($"/api/projects/{projectId}/members", new { email = "dev1@fd.dev", role = "Developer" });
        await owner.PostAsJsonAsync($"/api/projects/{projectId}/members", new { email = "dev2@fd.dev", role = "Developer" });
        var first = await UploadAsync(dev, projectId, "one.pdf");
        var second = await UploadAsync(dev, projectId, "two.pdf");

        Assert.Equal(HttpStatusCode.Forbidden, (await dev2.DeleteAsync($"/api/projects/{projectId}/drive/files/{first}?confirm=true")).StatusCode);
        Assert.True((await lead.DeleteAsync($"/api/projects/{projectId}/drive/files/{second}?confirm=true")).IsSuccessStatusCode);
    }

    [Fact]
    public void Spa_CSP_allows_only_the_configured_storage_host()
    {
        var dir = Directory.CreateTempSubdirectory().FullName;
        File.WriteAllText(Path.Combine(dir, "staticwebapp.config.json"),
            """{"globalHeaders":{"Content-Security-Policy":"img-src 'self' data: {storage}; connect-src 'self' {storage}"}}""");

        Assert.Equal("img-src 'self' data: https://acct.blob.core.windows.net; connect-src 'self' https://acct.blob.core.windows.net",
            Program.SpaHeaders(dir, "https://acct.blob.core.windows.net")!["Content-Security-Policy"]);
        Assert.Equal("img-src 'self' data:; connect-src 'self'", Program.SpaHeaders(dir, null)!["Content-Security-Policy"]);
        var config = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["Storage:ConnectionString"] = "DefaultEndpointsProtocol=https;AccountName=acct;AccountKey=a2V5;EndpointSuffix=core.windows.net",
        }).Build();
        Assert.Equal("https://acct.blob.core.windows.net", Files.FilesModule.StorageOrigin(config));
    }

    private async Task<Guid> UploadAsync(HttpClient client, Guid projectId, string name)
    {
        var upload = await (await client.PostAsJsonAsync($"/api/projects/{projectId}/drive/uploads", new { name, size = 1000 })).Content.ReadFromJsonAsync<JsonElement>();
        app.Blobs.Put(new Uri(upload.GetProperty("uploadUrl").GetString()!), 1000);
        var fileId = upload.GetProperty("fileId").GetGuid();
        Assert.Equal(HttpStatusCode.OK, (await client.PostAsync($"/api/projects/{projectId}/drive/files/{fileId}/confirm", null)).StatusCode);
        return fileId;
    }
}
