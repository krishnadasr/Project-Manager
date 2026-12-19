using Azure;
using Azure.Storage.Blobs;
using Azure.Storage.Blobs.Models;
using Azure.Storage.Blobs.Specialized;
using Azure.Storage.Sas;
using Microsoft.Extensions.Configuration;
using Microsoft.Net.Http.Headers;

namespace Files.Infrastructure;

/// <summary>Where file bytes live. The browser talks to it directly with short-lived links; the API only signs and checks.</summary>
public interface IFileStore
{
    /// <summary>False until Storage:ConnectionString is set (uploads answer 503).</summary>
    bool IsReady { get; }

    /// <summary>Creates the container and lets the app's origin PUT/GET from the browser (CORS).</summary>
    /// <param name="appOrigin">The SPA's origin.</param>
    /// <param name="ct">Cancels the call.</param>
    Task PrepareAsync(string appOrigin, CancellationToken ct);

    /// <summary>Create-only link for one blob.</summary>
    /// <param name="path">Blob path.</param>
    /// <param name="ttl">How long it works.</param>
    Uri UploadUrl(string path, TimeSpan ttl);

    /// <summary>Read-only link for one blob, with the name, type and inline/attachment fixed by the server.</summary>
    /// <param name="path">Blob path.</param>
    /// <param name="fileName">Name the browser saves it as.</param>
    /// <param name="contentType">Content type to serve.</param>
    /// <param name="inline">True to show in the browser (images, PDF).</param>
    /// <param name="ttl">How long it works.</param>
    Uri ReadUrl(string path, string fileName, string contentType, bool inline, TimeSpan ttl);

    /// <summary>Size of the stored blob, or null when there is none.</summary>
    /// <param name="path">Blob path.</param>
    /// <param name="ct">Cancels the call.</param>
    Task<long?> SizeAsync(string path, CancellationToken ct);

    /// <summary>Opens a stored blob for reading (server-side work such as thumbnails).</summary>
    /// <param name="path">Blob path.</param>
    /// <param name="ct">Cancels the call.</param>
    Task<Stream> OpenReadAsync(string path, CancellationToken ct);

    /// <summary>Writes a blob made by the server (thumbnails), replacing any old one.</summary>
    /// <param name="path">Blob path.</param>
    /// <param name="data">The bytes.</param>
    /// <param name="contentType">Content type to store.</param>
    /// <param name="ct">Cancels the call.</param>
    Task WriteAsync(string path, Stream data, string contentType, CancellationToken ct);

    /// <summary>Deletes the blob and its thumbnail if they exist.</summary>
    /// <param name="path">Blob path.</param>
    /// <param name="ct">Cancels the call.</param>
    Task DeleteAsync(string path, CancellationToken ct);
}

/// <summary>Azure Blob Storage (Azurite locally). Needs a key-based connection string to sign SAS links.</summary>
internal sealed class AzureBlobFileStore : IFileStore
{
    private readonly BlobContainerClient? _container;

    /// <summary>Reads Storage:ConnectionString and Storage:Container (default "files").</summary>
    /// <param name="config">App configuration.</param>
    public AzureBlobFileStore(IConfiguration config)
    {
        if (config["Storage:ConnectionString"] is { Length: > 0 } cs)
        {
            _container = new BlobServiceClient(cs).GetBlobContainerClient(config["Storage:Container"] ?? "files");
        }
    }

    /// <inheritdoc />
    public bool IsReady => _container is not null;

    /// <inheritdoc />
    public async Task PrepareAsync(string appOrigin, CancellationToken ct)
    {
        if (_container is null)
        {
            return;
        }

        await _container.CreateIfNotExistsAsync(PublicAccessType.None, cancellationToken: ct);
        var service = _container.GetParentBlobServiceClient();
        var props = (await service.GetPropertiesAsync(ct)).Value;
        props.Cors = [new BlobCorsRule { AllowedOrigins = appOrigin, AllowedMethods = "GET,HEAD,PUT", AllowedHeaders = "*", ExposedHeaders = "*", MaxAgeInSeconds = 3600 }];
        await service.SetPropertiesAsync(props, ct);
    }

    /// <inheritdoc />
    public Uri UploadUrl(string path, TimeSpan ttl) =>
        Container.GetBlobClient(path).GenerateSasUri(BlobSasPermissions.Create, DateTimeOffset.UtcNow.Add(ttl));

    /// <inheritdoc />
    public Uri ReadUrl(string path, string fileName, string contentType, bool inline, TimeSpan ttl) =>
        Container.GetBlobClient(path).GenerateSasUri(new BlobSasBuilder(BlobSasPermissions.Read, DateTimeOffset.UtcNow.Add(ttl))
        {
            BlobContainerName = Container.Name,
            BlobName = path,
            Resource = "b",
            ContentType = contentType,
            ContentDisposition = new ContentDispositionHeaderValue(inline ? "inline" : "attachment") { FileNameStar = fileName }.ToString(),
        });

    /// <inheritdoc />
    public async Task<long?> SizeAsync(string path, CancellationToken ct)
    {
        try
        {
            return (await Container.GetBlobClient(path).GetPropertiesAsync(cancellationToken: ct)).Value.ContentLength;
        }
        catch (RequestFailedException e) when (e.Status == 404)
        {
            return null;
        }
    }

    /// <inheritdoc />
    public async Task<Stream> OpenReadAsync(string path, CancellationToken ct) =>
        await Container.GetBlobClient(path).OpenReadAsync(cancellationToken: ct);

    /// <inheritdoc />
    public Task WriteAsync(string path, Stream data, string contentType, CancellationToken ct) =>
        Container.GetBlobClient(path).UploadAsync(data, new BlobUploadOptions { HttpHeaders = new BlobHttpHeaders { ContentType = contentType } }, ct);

    /// <inheritdoc />
    public async Task DeleteAsync(string path, CancellationToken ct)
    {
        await Container.GetBlobClient(path).DeleteIfExistsAsync(cancellationToken: ct);
        await Container.GetBlobClient(Thumbnails.PathOf(path)).DeleteIfExistsAsync(cancellationToken: ct);
    }

    private BlobContainerClient Container => _container ?? throw new InvalidOperationException("File storage is not configured (Storage:ConnectionString).");
}
