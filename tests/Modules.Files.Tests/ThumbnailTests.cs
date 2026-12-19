using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using SkiaSharp;
using TestSupport;

namespace Modules.Files.Tests;

/// <summary>Resized thumbnails (week-4 placeholder, done in week 5 follow-ups). Remaining cases are in TEST-PLAN.md.</summary>
public sealed class ThumbnailTests(TestApp app) : IClassFixture<TestApp>
{
    [Fact]
    public async Task Main_2000x1000_png_gets_a_480x240_webp_thumbnail_served_for_thumb_true()
    {
        var owner = await app.SignUpAsync("Tia Thumb", "tia@thumb.dev", "Thumb Main");
        var projectId = await TestApp.CreateProjectAsync(owner, "Pics", "PIC");
        using var bitmap = new SKBitmap(2000, 1000);
        bitmap.Erase(SKColors.SteelBlue);
        using var png = SKImage.FromBitmap(bitmap).Encode(SKEncodedImageFormat.Png, 100);

        var (fileId, path) = await UploadAsync(owner, projectId, "wide.png", png.ToArray());

        using var thumb = SKBitmap.Decode(app.Blobs.Bytes(path + ".thumb"));
        Assert.Equal((480, 240), (thumb.Width, thumb.Height));
        await owner.GetAsync($"/api/projects/{projectId}/drive/files/{fileId}/content?thumb=true");
        Assert.EndsWith(".thumb", app.Blobs.ReadLinks[^1].AbsolutePath);
    }

    [Fact]
    public async Task Edge_png_that_is_not_an_image_uploads_fine_and_thumb_true_serves_the_original()
    {
        var owner = await app.SignUpAsync("Bo Broken", "bo@thumb.dev", "Thumb Edge");
        var projectId = await TestApp.CreateProjectAsync(owner, "Junk", "JNK");

        var (fileId, path) = await UploadAsync(owner, projectId, "fake.png", "not an image"u8.ToArray());

        Assert.Null(app.Blobs.Bytes(path + ".thumb"));
        await owner.GetAsync($"/api/projects/{projectId}/drive/files/{fileId}/content?thumb=true");
        Assert.EndsWith(path, app.Blobs.ReadLinks[^1].AbsolutePath);
    }

    private async Task<(Guid FileId, string Path)> UploadAsync(HttpClient client, Guid projectId, string name, byte[] bytes)
    {
        var res = await client.PostAsJsonAsync($"/api/projects/{projectId}/drive/uploads", new { name, size = bytes.Length });
        var ticket = await res.Content.ReadFromJsonAsync<JsonElement>();
        var url = new Uri(ticket.GetProperty("uploadUrl").GetString()!);
        app.Blobs.Put(url, bytes);
        var fileId = ticket.GetProperty("fileId").GetGuid();
        Assert.Equal(HttpStatusCode.OK, (await client.PostAsync($"/api/projects/{projectId}/drive/files/{fileId}/confirm", null)).StatusCode);
        return (fileId, url.AbsolutePath.TrimStart('/'));
    }
}
