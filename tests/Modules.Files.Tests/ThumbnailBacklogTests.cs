using System.Buffers.Binary;
using System.Net;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using Files.Infrastructure;
using SkiaSharp;
using TestSupport;

namespace Modules.Files.Tests;

/// <summary>Milestone 2: the deferred thumbnail cases from TEST-PLAN.md (week-5 follow-up).</summary>
public sealed class ThumbnailBacklogTests(TestApp app) : IClassFixture<TestApp>
{
    [Fact]
    public void Jpeg_with_EXIF_orientation_6_comes_out_upright()
    {
        using var bitmap = new SKBitmap(200, 100);
        bitmap.Erase(SKColors.Olive);
        var jpeg = SKImage.FromBitmap(bitmap).Encode(SKEncodedImageFormat.Jpeg, 90).ToArray();
        // APP1 Exif segment with one IFD entry: Orientation (0x0112) = 6 (rotate 90° clockwise).
        byte[] app1 = [0xFF, 0xE1, 0x00, 0x22, .. "Exif\0\0"u8, 0x49, 0x49, 0x2A, 0x00, 0x08, 0, 0, 0, 0x01, 0x00, 0x12, 0x01, 0x03, 0x00, 0x01, 0, 0, 0, 0x06, 0, 0, 0, 0, 0, 0, 0];
        byte[] rotated = [.. jpeg[..2], .. app1, .. jpeg[2..]];

        using var thumb = SKBitmap.Decode(Thumbnails.Resize(new MemoryStream(rotated)));

        Assert.Equal((100, 200), (thumb.Width, thumb.Height));
    }

    [Fact]
    public void An_image_of_40_MP_plus_one_row_is_skipped_without_decoding()
    {
        var png = PngHeader(8000, 5001); // 40,008,000 pixels
        using (var codec = SKCodec.Create(new MemoryStream(png)))
        {
            Assert.Equal(8000, codec.Info.Width); // the header is readable, so the cap is what refuses it
        }

        Assert.Null(Thumbnails.Resize(new MemoryStream(png)));
    }

    [Fact]
    public async Task Two_confirms_at_once_both_get_a_thumbnail()
    {
        var owner = await app.SignUpAsync("Twin Thumb", "twin@thumb.tb.dev", "Twin Co");
        var projectId = await TestApp.CreateProjectAsync(owner, "Twins", "TWN");
        using var bitmap = new SKBitmap(1600, 1200);
        bitmap.Erase(SKColors.Teal);
        var png = SKImage.FromBitmap(bitmap).Encode(SKEncodedImageFormat.Png, 100).ToArray();
        var uploads = new List<(Guid Id, string Path)>();
        foreach (var name in new[] { "a.png", "b.png" })
        {
            var res = await (await owner.PostAsJsonAsync($"/api/projects/{projectId}/drive/uploads", new { name, size = png.Length })).Content.ReadFromJsonAsync<JsonElement>();
            var url = new Uri(res.GetProperty("uploadUrl").GetString()!);
            app.Blobs.Put(url, png);
            uploads.Add((res.GetProperty("fileId").GetGuid(), url.AbsolutePath.TrimStart('/')));
        }

        var confirms = await Task.WhenAll(uploads.Select(u => owner.PostAsync($"/api/projects/{projectId}/drive/files/{u.Id}/confirm", null)));

        Assert.All(confirms, r => Assert.Equal(HttpStatusCode.OK, r.StatusCode));
        Assert.All(uploads, u => Assert.NotNull(app.Blobs.Bytes(u.Path + ".thumb")));
    }

    /// <summary>A PNG signature, a valid IHDR chunk, one tiny IDAT and IEND (the pixels are never read).</summary>
    private static byte[] PngHeader(int width, int height)
    {
        var ihdr = new byte[13];
        BinaryPrimitives.WriteInt32BigEndian(ihdr.AsSpan(0), width);
        BinaryPrimitives.WriteInt32BigEndian(ihdr.AsSpan(4), height);
        ihdr[8] = 8; // bit depth
        ihdr[9] = 6; // RGBA
        return [0x89, .. "PNG\r\n\x1a\n"u8, .. Chunk("IHDR", ihdr), .. Chunk("IDAT", [0x78, 0x9C, 0x03, 0x00, 0x00, 0x00, 0x00, 0x01]), .. Chunk("IEND", [])];
    }

    private static byte[] Chunk(string type, byte[] data)
    {
        byte[] body = [.. Encoding.ASCII.GetBytes(type), .. data];
        var head = new byte[4];
        var crc = new byte[4];
        BinaryPrimitives.WriteInt32BigEndian(head, data.Length);
        BinaryPrimitives.WriteUInt32BigEndian(crc, Crc32(body));
        return [.. head, .. body, .. crc];
    }

    private static uint Crc32(byte[] data)
    {
        var c = 0xFFFFFFFFu;
        foreach (var b in data)
        {
            c ^= b;
            for (var k = 0; k < 8; k++)
            {
                c = (c & 1) != 0 ? 0xEDB88320u ^ (c >> 1) : c >> 1;
            }
        }

        return c ^ 0xFFFFFFFFu;
    }
}
