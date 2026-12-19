using Files.Infrastructure;

namespace TestSupport;

/// <summary>Blob storage in memory: tests "PUT" through <see cref="Put"/> as the browser would with the signed link.</summary>
public sealed class MemoryFileStore : IFileStore
{
    private readonly Dictionary<string, long> _blobs = [];
    private readonly Dictionary<string, byte[]> _bytes = [];

    public bool IsReady => true;

    /// <summary>Every read link handed out (a test checks none was issued).</summary>
    public List<Uri> ReadLinks { get; } = [];

    public Task PrepareAsync(string appOrigin, CancellationToken ct) => Task.CompletedTask;

    public Uri UploadUrl(string path, TimeSpan ttl) => new($"https://blob.test/{path}?sp=c");

    public Uri ReadUrl(string path, string fileName, string contentType, bool inline, TimeSpan ttl)
    {
        var url = new Uri($"https://blob.test/{path}?sp=r&inline={inline}");
        lock (ReadLinks)
        {
            ReadLinks.Add(url);
        }

        return url;
    }

    public Task<long?> SizeAsync(string path, CancellationToken ct)
    {
        lock (_blobs)
        {
            return Task.FromResult(_blobs.TryGetValue(path, out var size) ? size : (long?)null);
        }
    }

    public Task<Stream> OpenReadAsync(string path, CancellationToken ct)
    {
        lock (_blobs)
        {
            return Task.FromResult<Stream>(new MemoryStream(_bytes.GetValueOrDefault(path) ?? []));
        }
    }

    public async Task WriteAsync(string path, Stream data, string contentType, CancellationToken ct)
    {
        using var copy = new MemoryStream();
        await data.CopyToAsync(copy, ct);
        lock (_blobs)
        {
            _bytes[path] = copy.ToArray();
            _blobs[path] = copy.Length;
        }
    }

    public Task DeleteAsync(string path, CancellationToken ct)
    {
        lock (_blobs)
        {
            foreach (var p in new[] { path, Files.Infrastructure.Thumbnails.PathOf(path) })
            {
                _blobs.Remove(p);
                _bytes.Remove(p);
            }
        }

        return Task.CompletedTask;
    }

    /// <summary>The browser's PUT to an upload link.</summary>
    public void Put(Uri uploadUrl, long size)
    {
        lock (_blobs)
        {
            _blobs[uploadUrl.AbsolutePath.TrimStart('/')] = size;
        }
    }

    /// <summary>The browser's PUT with real bytes (image tests).</summary>
    public void Put(Uri uploadUrl, byte[] bytes)
    {
        lock (_blobs)
        {
            var path = uploadUrl.AbsolutePath.TrimStart('/');
            _blobs[path] = bytes.Length;
            _bytes[path] = bytes;
        }
    }

    /// <summary>Bytes stored at a path, or null.</summary>
    public byte[]? Bytes(string path)
    {
        lock (_blobs)
        {
            return _bytes.GetValueOrDefault(path);
        }
    }

    /// <summary>Number of blobs stored.</summary>
    public int Count
    {
        get
        {
            lock (_blobs)
            {
                return _blobs.Count;
            }
        }
    }
}
