namespace Rpms.Application.Deliverables;

/// <summary>
/// Private file store of the deliverables (SRS 4.2, 5.1 #11). The database keeps only the blob name; a file is
/// read through a short-lived read-only link, never through a public URL.
/// </summary>
public interface IFileStorage
{
    Task UploadAsync(string blobName, Stream content, string contentType, CancellationToken ct);

    /// <summary>Does nothing when the file does not exist.</summary>
    Task DeleteAsync(string blobName, CancellationToken ct);

    /// <summary>
    /// A link that only reads this file, saved as <paramref name="fileName"/>, until <paramref name="expiresAt"/>.
    /// A relative link is served by the API itself.
    /// </summary>
    Uri CreateReadLink(string blobName, string fileName, DateTimeOffset expiresAt);
}
