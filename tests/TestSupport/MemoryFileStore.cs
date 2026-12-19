using Files.Infrastructure;

namespace TestSupport;

/// <summary>Blob storage in memory: tests "PUT" through <see cref="Put"/> as the browser would with the signed link.</summary>
public sealed class MemoryFileStore : IFileStore
{
    private readonly Dictionary<string, long> _blobs = [];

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

    public Task DeleteAsync(string path, CancellationToken ct)
    {
        lock (_blobs)
        {
            _blobs.Remove(path);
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
