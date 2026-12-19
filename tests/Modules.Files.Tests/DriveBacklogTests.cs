using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Files.Domain;
using Files.Infrastructure;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Platform;
using SkiaSharp;
using TestSupport;

namespace Modules.Files.Tests;

/// <summary>Milestone 2: the deferred Week 4 Drive and attachment cases from TEST-PLAN.md (quota, links, trash, cleanup, rules).</summary>
public sealed class DriveBacklogTests(TestApp app) : IClassFixture<TestApp>
{
    [Fact]
    public async Task Exactly_25_MB_is_allowed_and_one_byte_more_is_413()
    {
        var (owner, projectId, _) = await OrgAsync("q25");

        Assert.Equal(HttpStatusCode.OK, (await Announce(owner, projectId, "big.zip", 26214400)).StatusCode);
        Assert.Equal(HttpStatusCode.RequestEntityTooLarge, (await Announce(owner, projectId, "big.zip", 26214401)).StatusCode);
    }

    [Fact]
    public void Plan_quotas_are_2_GB_Free_and_50_GB_paid()
    {
        Assert.Equal(2L << 30, Plans.StorageQuotaBytes(Plans.Free));
        Assert.Equal(50L << 30, Plans.StorageQuotaBytes("Pro"));
        Assert.Equal(200L << 30, Plans.StorageQuotaBytes("Business"));
    }

    [Fact]
    public async Task Blocked_types_are_400_in_any_case()
    {
        var (owner, projectId, _) = await OrgAsync("blk");
        foreach (var name in new[] { "a.exe", "a.bat", "a.cmd", "a.ps1", "a.sh", "a.js", "a.html", "a.htm", "a.svg", "a.xml", "a.SVG", "a.Exe" })
        {
            Assert.True(HttpStatusCode.BadRequest == (await Announce(owner, projectId, name, 10)).StatusCode, name);
        }
    }

    [Fact]
    public async Task Thumbnails_do_not_count_toward_the_quota_and_storage_matches_the_drive()
    {
        var (owner, projectId, _) = await OrgAsync("thq");
        using var bitmap = new SKBitmap(1200, 800);
        bitmap.Erase(SKColors.Coral);
        var png = SKImage.FromBitmap(bitmap).Encode(SKEncodedImageFormat.Png, 100).ToArray();
        var (_, path) = await UploadAsync(owner, projectId, "pic.png", png);
        Assert.NotNull(app.Blobs.Bytes(path + ".thumb"));

        var storage = await owner.GetFromJsonAsync<JsonElement>("/api/org/storage");
        var drive = await owner.GetFromJsonAsync<JsonElement>($"/api/projects/{projectId}/drive");
        Assert.Equal(png.Length, storage.GetProperty("usedBytes").GetInt64());
        Assert.Equal(storage.GetRawText(), drive.GetProperty("storage").GetRawText());
    }

    [Fact]
    public async Task A_file_on_2_tickets_stays_at_1_link_and_moves_to_trash_at_0_then_purges_after_30_days()
    {
        var (owner, projectId, orgId) = await OrgAsync("lnk");
        var t1 = await TicketAsync(owner, projectId);
        var t2 = await TicketAsync(owner, projectId);
        var (fileId, path) = await UploadAsync(owner, projectId, "spec.pdf", new byte[100], t1);
        await WithDb(orgId, db => db.Links.Add(new FileLink { FileId = fileId, ProjectId = projectId, TicketId = t2 }));

        Assert.Equal(HttpStatusCode.NoContent, (await owner.DeleteAsync($"/api/projects/{projectId}/tickets/{t1}/attachments/{fileId}")).StatusCode);
        var file = await FileAsync(owner, projectId, fileId);
        Assert.Equal(JsonValueKind.Null, file.GetProperty("deletedAt").ValueKind);
        Assert.Equal(1, file.GetProperty("usedIn").GetArrayLength());

        Assert.Equal(HttpStatusCode.NoContent, (await owner.DeleteAsync($"/api/projects/{projectId}/tickets/{t2}/attachments/{fileId}")).StatusCode);
        Assert.NotEqual(JsonValueKind.Null, (await FileAsync(owner, projectId, fileId)).GetProperty("deletedAt").ValueKind);

        await FileCleanup.RunAsync(app.Services, DateTimeOffset.UtcNow.AddDays(29));
        Assert.Equal(1, await WithDb(orgId, db => db.Files.CountAsync(f => f.Id == fileId)));
        Assert.True(await FileCleanup.RunAsync(app.Services, DateTimeOffset.UtcNow.AddDays(31)) >= 1);
        Assert.Equal(0, await WithDb(orgId, db => db.Files.CountAsync(f => f.Id == fileId)));
    }

    [Fact]
    public async Task Trash_older_than_30_days_with_a_link_is_kept()
    {
        var (owner, projectId, orgId) = await OrgAsync("kpt");
        var t1 = await TicketAsync(owner, projectId);
        var (fileId, _) = await UploadAsync(owner, projectId, "keep.pdf", new byte[100], t1);
        await WithDb(orgId, async db => (await db.Files.SingleAsync(f => f.Id == fileId)).DeletedAt = DateTimeOffset.UtcNow);

        await FileCleanup.RunAsync(app.Services, DateTimeOffset.UtcNow.AddDays(31));

        Assert.Equal(1, await WithDb(orgId, db => db.Files.CountAsync(f => f.Id == fileId)));
    }

    [Fact]
    public async Task Unconfirmed_upload_older_than_24_h_is_removed_and_one_23_h_old_stays()
    {
        var (owner, projectId, orgId) = await OrgAsync("pnd");
        var res = await (await Announce(owner, projectId, "half.pdf", 10)).Content.ReadFromJsonAsync<JsonElement>();
        var fileId = res.GetProperty("fileId").GetGuid();
        app.Blobs.Put(new Uri(res.GetProperty("uploadUrl").GetString()!), 10);
        var path = new Uri(res.GetProperty("uploadUrl").GetString()!).AbsolutePath.TrimStart('/');

        await FileCleanup.RunAsync(app.Services, DateTimeOffset.UtcNow.AddHours(23));
        Assert.Equal(1, await WithDb(orgId, db => db.Files.CountAsync(f => f.Id == fileId)));

        await FileCleanup.RunAsync(app.Services, DateTimeOffset.UtcNow.AddHours(25));
        Assert.Equal(0, await WithDb(orgId, db => db.Files.CountAsync(f => f.Id == fileId)));
        Assert.Null(await app.Blobs.SizeAsync(path, default));
    }

    [Fact]
    public async Task Confirm_with_the_wrong_size_is_400_and_nothing_kept_and_with_no_blob_is_409()
    {
        var (owner, projectId, orgId) = await OrgAsync("cnf");
        var wrong = await (await Announce(owner, projectId, "a.pdf", 10)).Content.ReadFromJsonAsync<JsonElement>();
        app.Blobs.Put(new Uri(wrong.GetProperty("uploadUrl").GetString()!), 11);
        Assert.Equal(HttpStatusCode.BadRequest, (await owner.PostAsync($"/api/projects/{projectId}/drive/files/{wrong.GetProperty("fileId")}/confirm", null)).StatusCode);
        Assert.Equal(0, await WithDb(orgId, db => db.Files.CountAsync()));

        var none = await (await Announce(owner, projectId, "b.pdf", 10)).Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal(HttpStatusCode.Conflict, (await owner.PostAsync($"/api/projects/{projectId}/drive/files/{none.GetProperty("fileId")}/confirm", null)).StatusCode);
    }

    [Fact]
    public async Task Cancelled_upload_leaves_no_pending_row()
    {
        var (owner, projectId, orgId) = await OrgAsync("cnc");
        var res = await (await Announce(owner, projectId, "c.pdf", 10)).Content.ReadFromJsonAsync<JsonElement>();

        Assert.Equal(HttpStatusCode.NoContent, (await owner.DeleteAsync($"/api/projects/{projectId}/drive/files/{res.GetProperty("fileId")}")).StatusCode);
        Assert.Equal(0, await WithDb(orgId, db => db.Files.CountAsync()));
    }

    [Fact]
    public async Task Read_link_is_inline_for_images_and_pdfs_and_an_attachment_otherwise()
    {
        var (owner, projectId, _) = await OrgAsync("inl");
        foreach (var (name, inline) in new[] { ("a.pdf", true), ("a.jpg", true), ("a.zip", false), ("a.docx", false) })
        {
            var (fileId, _) = await UploadAsync(owner, projectId, name, new byte[10]);
            var res = await owner.GetAsync($"/api/projects/{projectId}/drive/files/{fileId}/content");
            Assert.Equal(HttpStatusCode.Redirect, res.StatusCode);
            Assert.Contains($"inline={inline}", res.Headers.Location!.Query);
        }
    }

    [Fact]
    public async Task Deleting_a_used_file_is_409_with_the_list_then_confirm_trashes_it_and_restore_puts_Assets_files_at_the_top()
    {
        var (owner, projectId, _) = await OrgAsync("del");
        var t1 = await TicketAsync(owner, projectId);
        var (fileId, _) = await UploadAsync(owner, projectId, "used.pdf", new byte[10], t1);

        var refused = await owner.DeleteAsync($"/api/projects/{projectId}/drive/files/{fileId}");
        Assert.Equal(HttpStatusCode.Conflict, refused.StatusCode);
        Assert.Equal(1, (await refused.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("usedIn").GetArrayLength());
        Assert.Equal(HttpStatusCode.NoContent, (await owner.DeleteAsync($"/api/projects/{projectId}/drive/files/{fileId}?confirm=true")).StatusCode);
        Assert.Empty((await owner.GetFromJsonAsync<JsonElement[]>($"/api/projects/{projectId}/tickets/{t1}/attachments"))!);

        var restored = await (await owner.PostAsync($"/api/projects/{projectId}/drive/files/{fileId}/restore", null)).Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal(JsonValueKind.Null, restored.GetProperty("folderId").ValueKind);
        Assert.Equal(JsonValueKind.Null, restored.GetProperty("deletedAt").ValueKind);
    }

    [Fact]
    public async Task Assets_cannot_be_renamed_moved_or_deleted_and_files_do_not_move_in_or_out()
    {
        var (owner, projectId, _) = await OrgAsync("ast");
        var t1 = await TicketAsync(owner, projectId);
        var (assetFile, _) = await UploadAsync(owner, projectId, "shot.png", new byte[10], t1);
        var (looseFile, _) = await UploadAsync(owner, projectId, "loose.pdf", new byte[10]);
        var drive = await owner.GetFromJsonAsync<JsonElement>($"/api/projects/{projectId}/drive");
        var assets = drive.GetProperty("folders").EnumerateArray().Single(f => f.GetProperty("kind").GetString() == "Assets").GetProperty("id").GetGuid();
        var specs = await (await owner.PostAsJsonAsync($"/api/projects/{projectId}/drive/folders", new { name = "Specs" })).Content.ReadFromJsonAsync<JsonElement>();

        Assert.Equal(HttpStatusCode.BadRequest, (await owner.PatchAsJsonAsync($"/api/projects/{projectId}/drive/folders/{assets}", new { name = "Mine" })).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await owner.PatchAsJsonAsync($"/api/projects/{projectId}/drive/folders/{assets}", new { folderId = specs.GetProperty("id").GetGuid() })).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await owner.DeleteAsync($"/api/projects/{projectId}/drive/folders/{assets}")).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await owner.PatchAsJsonAsync($"/api/projects/{projectId}/drive/files/{assetFile}", new { toRoot = true })).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await owner.PatchAsJsonAsync($"/api/projects/{projectId}/drive/files/{looseFile}", new { folderId = assets })).StatusCode);
    }

    [Fact]
    public async Task Folder_into_its_own_child_is_400_and_a_folder_deletes_only_when_empty()
    {
        var (owner, projectId, _) = await OrgAsync("fld");
        var parent = (await (await owner.PostAsJsonAsync($"/api/projects/{projectId}/drive/folders", new { name = "Parent" })).Content.ReadFromJsonAsync<JsonElement>()).GetProperty("id").GetGuid();
        var child = (await (await owner.PostAsJsonAsync($"/api/projects/{projectId}/drive/folders", new { name = "Child", parentId = parent })).Content.ReadFromJsonAsync<JsonElement>()).GetProperty("id").GetGuid();

        Assert.Equal(HttpStatusCode.BadRequest, (await owner.PatchAsJsonAsync($"/api/projects/{projectId}/drive/folders/{parent}", new { folderId = child })).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await owner.PatchAsJsonAsync($"/api/projects/{projectId}/drive/folders/{parent}", new { folderId = parent })).StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, (await owner.DeleteAsync($"/api/projects/{projectId}/drive/folders/{parent}")).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, (await owner.DeleteAsync($"/api/projects/{projectId}/drive/folders/{child}")).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, (await owner.DeleteAsync($"/api/projects/{projectId}/drive/folders/{parent}")).StatusCode);
    }

    [Fact]
    public async Task Developer_renames_and_deletes_own_files_only_and_PM_any()
    {
        var (owner, projectId, _) = await OrgAsync("own");
        var dev = await app.InviteAndJoinAsync(owner, "Dev Own", "dev@own.dev", OrgRole.Member);
        var dev2 = await app.InviteAndJoinAsync(owner, "Dev Two", "dev2@own.dev", OrgRole.Member);
        await owner.PostAsJsonAsync($"/api/projects/{projectId}/members", new { email = "dev@own.dev", role = "Developer" });
        await owner.PostAsJsonAsync($"/api/projects/{projectId}/members", new { email = "dev2@own.dev", role = "Developer" });
        var (mine, _) = await UploadAsync(dev, projectId, "mine.pdf", new byte[10]);

        Assert.Equal(HttpStatusCode.Forbidden, (await dev2.PatchAsJsonAsync($"/api/projects/{projectId}/drive/files/{mine}", new { name = "theirs.pdf" })).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await dev.PatchAsJsonAsync($"/api/projects/{projectId}/drive/files/{mine}", new { name = "renamed.pdf" })).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await dev.PatchAsJsonAsync($"/api/projects/{projectId}/drive/files/{mine}", new { name = "renamed.exe" })).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, (await owner.DeleteAsync($"/api/projects/{projectId}/drive/files/{mine}")).StatusCode);
    }

    [Fact]
    public async Task Deleting_a_file_for_good_removes_its_thumbnail_blob()
    {
        var (owner, projectId, _) = await OrgAsync("thd");
        using var bitmap = new SKBitmap(600, 600);
        var png = SKImage.FromBitmap(bitmap).Encode(SKEncodedImageFormat.Png, 100).ToArray();
        var (fileId, path) = await UploadAsync(owner, projectId, "gone.png", png);
        Assert.NotNull(app.Blobs.Bytes(path + ".thumb"));
        await owner.DeleteAsync($"/api/projects/{projectId}/drive/files/{fileId}");

        await FileCleanup.RunAsync(app.Services, DateTimeOffset.UtcNow.AddDays(31));

        Assert.Null(app.Blobs.Bytes(path + ".thumb"));
        Assert.Null(app.Blobs.Bytes(path));
    }

    private async Task<(HttpClient Owner, Guid ProjectId, Guid OrgId)> OrgAsync(string tag)
    {
        var owner = await app.SignUpAsync("Ola Drive", $"ola@{tag}.dev", $"Drive {tag}");
        var projectId = await TestApp.CreateProjectAsync(owner, "Drive", tag.ToUpperInvariant());
        var orgId = (await owner.GetFromJsonAsync<JsonElement>("/api/auth/me")).GetProperty("orgId").GetGuid();
        return (owner, projectId, orgId);
    }

    private static Task<HttpResponseMessage> Announce(HttpClient client, Guid projectId, string name, long size, Guid? ticketId = null) =>
        client.PostAsJsonAsync($"/api/projects/{projectId}/drive/uploads", new { name, size, ticketId });

    private async Task<(Guid FileId, string Path)> UploadAsync(HttpClient client, Guid projectId, string name, byte[] bytes, Guid? ticketId = null)
    {
        var res = await Announce(client, projectId, name, bytes.Length, ticketId);
        Assert.Equal(HttpStatusCode.OK, res.StatusCode);
        var ticket = await res.Content.ReadFromJsonAsync<JsonElement>();
        var url = new Uri(ticket.GetProperty("uploadUrl").GetString()!);
        app.Blobs.Put(url, bytes);
        var fileId = ticket.GetProperty("fileId").GetGuid();
        Assert.Equal(HttpStatusCode.OK, (await client.PostAsync($"/api/projects/{projectId}/drive/files/{fileId}/confirm", null)).StatusCode);
        return (fileId, url.AbsolutePath.TrimStart('/'));
    }

    private static async Task<JsonElement> FileAsync(HttpClient client, Guid projectId, Guid fileId) =>
        (await client.GetFromJsonAsync<JsonElement>($"/api/projects/{projectId}/drive")).GetProperty("files").EnumerateArray().Single(f => f.GetProperty("id").GetGuid() == fileId);

    private static async Task<Guid> TicketAsync(HttpClient client, Guid projectId)
    {
        var res = await client.PostAsJsonAsync($"/api/projects/{projectId}/tickets", new { type = "Task", title = "Attach" });
        return (await res.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("id").GetGuid();
    }

    private async Task<T> WithDb<T>(Guid orgId, Func<FilesDbContext, Task<T>> work)
    {
        await using var scope = app.Services.CreateAsyncScope();
        using var asOrg = scope.ServiceProvider.GetRequiredService<TenantContext>().Use(orgId);
        return await work(scope.ServiceProvider.GetRequiredService<FilesDbContext>());
    }

    private Task WithDb(Guid orgId, Action<FilesDbContext> change) => WithDb(orgId, async db =>
    {
        change(db);
        return await db.SaveChangesAsync();
    });

    private Task WithDb(Guid orgId, Func<FilesDbContext, Task> change) => WithDb(orgId, async db =>
    {
        await change(db);
        return await db.SaveChangesAsync();
    });
}
