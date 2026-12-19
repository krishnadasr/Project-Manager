using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Files.Domain;
using Files.Infrastructure;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Platform;
using TestSupport;

namespace Modules.Files.Tests;

/// <summary>Week-4 required tests (docs/week-4/PLAN.md): attachment main case and the quota edge. The rest are in TEST-PLAN.md.</summary>
public sealed class DriveTests(TestApp app) : IClassFixture<TestApp>
{
    private const long Mb = 1024 * 1024;

    [Fact]
    public async Task Main_2_MB_image_on_PRJ_1_is_in_the_ticket_and_in_Assets_used_in_PRJ_1()
    {
        var owner = await app.SignUpAsync("Ola Owner", "ola@drive.dev", "Drive Main");
        var projectId = await TestApp.CreateProjectAsync(owner, "Project", "PRJ");
        var ticketId = await TicketAsync(owner, projectId);

        var upload = await owner.PostAsJsonAsync($"/api/projects/{projectId}/drive/uploads", new { name = "checkout.png", size = 2 * Mb, ticketId });
        Assert.Equal(HttpStatusCode.OK, upload.StatusCode);
        var ticket = await upload.Content.ReadFromJsonAsync<JsonElement>();
        app.Blobs.Put(new Uri(ticket.GetProperty("uploadUrl").GetString()!), 2 * Mb);
        var fileId = ticket.GetProperty("fileId").GetGuid();
        Assert.Equal(HttpStatusCode.OK, (await owner.PostAsync($"/api/projects/{projectId}/drive/files/{fileId}/confirm", null)).StatusCode);

        var attachments = await owner.GetFromJsonAsync<JsonElement[]>($"/api/projects/{projectId}/tickets/{ticketId}/attachments");
        var attached = Assert.Single(attachments!).GetProperty("file");
        Assert.Equal(fileId, attached.GetProperty("id").GetGuid());

        var drive = await owner.GetFromJsonAsync<JsonElement>($"/api/projects/{projectId}/drive");
        var assets = Assert.Single(drive.GetProperty("folders").EnumerateArray(), f => f.GetProperty("kind").GetString() == "Assets");
        var file = Assert.Single(drive.GetProperty("files").EnumerateArray());
        Assert.Equal(assets.GetProperty("id").GetGuid(), file.GetProperty("folderId").GetGuid());
        Assert.Equal(2 * Mb, file.GetProperty("size").GetInt64());
        Assert.True(file.GetProperty("image").GetBoolean());
        Assert.Equal("PRJ-1", Assert.Single(file.GetProperty("usedIn").EnumerateArray()).GetProperty("key").GetString());
    }

    [Fact]
    public async Task Edge_org_at_2047_of_2048_MB_cannot_start_a_2_MB_upload_and_nothing_is_stored()
    {
        var owner = await app.SignUpAsync("Qia Quota", "qia@drive.dev", "Drive Quota");
        var projectId = await TestApp.CreateProjectAsync(owner, "Full", "FUL");
        var orgId = (await owner.GetFromJsonAsync<JsonElement>("/api/auth/me")).GetProperty("orgId").GetGuid();
        Assert.Equal(2048 * Mb, Plans.StorageQuotaBytes(Plans.Free)); // FR-17.9 Free = 2 GB
        await SeedAsync(orgId, projectId, 2047 * Mb);
        var blobsBefore = app.Blobs.Count;

        var res = await owner.PostAsJsonAsync($"/api/projects/{projectId}/drive/uploads", new { name = "spec.pdf", size = 2 * Mb });

        Assert.Equal(HttpStatusCode.RequestEntityTooLarge, res.StatusCode);
        Assert.False((await res.Content.ReadFromJsonAsync<JsonElement>()).TryGetProperty("uploadUrl", out _));
        Assert.Equal(blobsBefore, app.Blobs.Count);
        Assert.Equal(1, await CountFilesAsync(orgId));
    }

    private async Task SeedAsync(Guid orgId, Guid projectId, long size)
    {
        await using var scope = app.Services.CreateAsyncScope();
        using var asOrg = scope.ServiceProvider.GetRequiredService<TenantContext>().Use(orgId);
        var db = scope.ServiceProvider.GetRequiredService<FilesDbContext>();
        db.Files.Add(new DriveFile { ProjectId = projectId, Name = "big.zip", ContentType = "application/zip", Size = size, UploadedByName = "Seed", ConfirmedAt = DateTimeOffset.UtcNow });
        await db.SaveChangesAsync();
    }

    private async Task<int> CountFilesAsync(Guid orgId)
    {
        await using var scope = app.Services.CreateAsyncScope();
        using var asOrg = scope.ServiceProvider.GetRequiredService<TenantContext>().Use(orgId);
        return await scope.ServiceProvider.GetRequiredService<FilesDbContext>().Files.CountAsync();
    }

    private static async Task<Guid> TicketAsync(HttpClient client, Guid projectId)
    {
        var res = await client.PostAsJsonAsync($"/api/projects/{projectId}/tickets", new { type = "Task", title = "Checkout" });
        return (await res.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("id").GetGuid();
    }
}
