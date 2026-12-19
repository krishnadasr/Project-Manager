using SkiaSharp;

namespace Files.Infrastructure;

/// <summary>Small WebP previews of uploaded images, stored next to the original as "{blob}.thumb".</summary>
public static class Thumbnails
{
    /// <summary>Longest side of a thumbnail in pixels (fits 2x screens in the grid and ticket strip).</summary>
    public const int MaxSide = 480;

    /// <summary>Images with more pixels are skipped: a full PNG decode must fit the 0.5 GiB container.</summary>
    public const long MaxPixels = 40_000_000;

    // One resize at a time per process keeps peak memory to one decoded image.
    private static readonly SemaphoreSlim OneAtATime = new(1, 1);

    /// <summary>Blob path of a file's thumbnail.</summary>
    /// <param name="blobPath">The original's blob path.</param>
    public static string PathOf(string blobPath) => blobPath + ".thumb";

    /// <summary>Reads the original, writes its thumbnail. False when it isn't a readable image or is too big.</summary>
    /// <param name="store">The blob store.</param>
    /// <param name="blobPath">The original's blob path.</param>
    /// <param name="ct">Cancels the call.</param>
    public static async Task<bool> MakeAsync(IFileStore store, string blobPath, CancellationToken ct)
    {
        await OneAtATime.WaitAsync(ct);
        try
        {
            using var source = new MemoryStream();
            await using (var blob = await store.OpenReadAsync(blobPath, ct))
            {
                await blob.CopyToAsync(source, ct);
            }

            source.Position = 0;
            var webp = Resize(source);
            if (webp is null)
            {
                return false;
            }

            await store.WriteAsync(PathOf(blobPath), new MemoryStream(webp), "image/webp", ct);
            return true;
        }
        finally
        {
            OneAtATime.Release();
        }
    }

    /// <summary>Decodes an image and returns a WebP at most <see cref="MaxSide"/> on its longest side, upright; null if it can't.</summary>
    /// <param name="source">Image bytes (seekable).</param>
    public static byte[]? Resize(Stream source)
    {
        using var codec = SKCodec.Create(source);
        if (codec is null)
        {
            return null;
        }

        var (w, h) = (codec.Info.Width, codec.Info.Height);
        if (w <= 0 || h <= 0 || (long)w * h > MaxPixels)
        {
            return null;
        }

        var scale = Math.Min(1f, (float)MaxSide / Math.Max(w, h));
        var decoded = codec.GetScaledDimensions(scale); // JPEG decodes straight at a smaller size; other formats at full size
        using var full = new SKBitmap(new SKImageInfo(decoded.Width, decoded.Height, SKColorType.Rgba8888, SKAlphaType.Premul));
        if (codec.GetPixels(full.Info, full.GetPixels()) is not (SKCodecResult.Success or SKCodecResult.IncompleteInput))
        {
            return null;
        }

        var size = new SKImageInfo(Math.Max(1, (int)Math.Round(w * scale)), Math.Max(1, (int)Math.Round(h * scale)), SKColorType.Rgba8888, SKAlphaType.Premul);
        using var small = full.Resize(size, new SKSamplingOptions(SKFilterMode.Linear, SKMipmapMode.Linear));
        if (small is null)
        {
            return null;
        }

        // shortcut: only the rotations phones write (EXIF 3, 6, 8); mirrored origins stay as stored. Add them if a camera sends them.
        var degrees = codec.EncodedOrigin switch
        {
            SKEncodedOrigin.BottomRight => 180,
            SKEncodedOrigin.RightTop => 90,
            SKEncodedOrigin.LeftBottom => 270,
            _ => 0,
        };
        using var rotated = degrees == 0 ? null : Rotate(small, degrees);
        using var image = SKImage.FromBitmap(rotated ?? small);
        using var data = image.Encode(SKEncodedImageFormat.Webp, 80);
        return data?.ToArray();
    }

    private static SKBitmap Rotate(SKBitmap b, int degrees)
    {
        var swap = degrees != 180;
        var r = new SKBitmap(swap ? b.Height : b.Width, swap ? b.Width : b.Height);
        using var canvas = new SKCanvas(r);
        canvas.Translate(r.Width / 2f, r.Height / 2f);
        canvas.RotateDegrees(degrees);
        canvas.Translate(-b.Width / 2f, -b.Height / 2f);
        using var image = SKImage.FromBitmap(b);
        canvas.DrawImage(image, 0, 0, SKSamplingOptions.Default);
        return r;
    }
}
