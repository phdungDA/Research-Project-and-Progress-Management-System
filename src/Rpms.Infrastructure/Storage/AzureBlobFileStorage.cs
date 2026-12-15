using Azure.Storage.Blobs;
using Azure.Storage.Blobs.Models;
using Azure.Storage.Sas;
using Rpms.Application.Deliverables;

namespace Rpms.Infrastructure.Storage;

/// <summary>
/// Files in a private Azure Blob Storage container (SRS 4.2). The connection string must carry the account key,
/// which signs the read-only SAS links.
/// </summary>
public sealed class AzureBlobFileStorage(string connectionString, string containerName) : IFileStorage
{
    private readonly BlobContainerClient _container = new(connectionString, containerName);
    private bool _containerReady;

    public async Task UploadAsync(string blobName, Stream content, string contentType, CancellationToken ct)
    {
        if (!_containerReady)
        {
            await _container.CreateIfNotExistsAsync(PublicAccessType.None, cancellationToken: ct);
            _containerReady = true;
        }

        await _container.GetBlobClient(blobName).UploadAsync(
            content, new BlobUploadOptions { HttpHeaders = new BlobHttpHeaders { ContentType = contentType } }, ct);
    }

    public Task DeleteAsync(string blobName, CancellationToken ct) =>
        _container.DeleteBlobIfExistsAsync(blobName, cancellationToken: ct);

    public Uri CreateReadLink(string blobName, string fileName, DateTimeOffset expiresAt)
    {
        var sas = new BlobSasBuilder(BlobSasPermissions.Read, expiresAt)
        {
            BlobContainerName = _container.Name,
            BlobName = blobName,
            Resource = "b",
            ContentDisposition = $"attachment; filename*=UTF-8''{Uri.EscapeDataString(fileName)}",
        };
        return _container.GetBlobClient(blobName).GenerateSasUri(sas);
    }
}
