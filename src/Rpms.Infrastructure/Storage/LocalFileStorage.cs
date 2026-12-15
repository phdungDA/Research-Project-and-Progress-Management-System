using System.Security.Cryptography;
using System.Text;
using Rpms.Application.Deliverables;

namespace Rpms.Infrastructure.Storage;

/// <summary>
/// Stand-in for Azure Blob Storage on a developer machine and in tests: files under a local folder, read through
/// signed links that the API serves and that expire like a SAS link. The key lives in memory, so links stop
/// working when the API restarts. Never used in Production (SRS 4.2: no files on the App Service disk).
/// </summary>
public sealed class LocalFileStorage(string rootPath, TimeProvider clock) : IFileStorage
{
    public const string LinkPath = "/api/v1/local-files/";

    private readonly string _root = Path.GetFullPath(rootPath);
    private readonly byte[] _key = RandomNumberGenerator.GetBytes(32);

    public async Task UploadAsync(string blobName, Stream content, string contentType, CancellationToken ct)
    {
        var path = PathOf(blobName);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        await using var file = File.Create(path);
        await content.CopyToAsync(file, ct);
    }

    public Task DeleteAsync(string blobName, CancellationToken ct)
    {
        var path = PathOf(blobName);
        if (File.Exists(path))
        {
            File.Delete(path);
        }

        return Task.CompletedTask;
    }

    public Uri CreateReadLink(string blobName, string fileName, DateTimeOffset expiresAt)
    {
        var expires = expiresAt.ToUnixTimeSeconds();
        return new Uri(
            $"{LinkPath}{blobName}?expires={expires}&name={Uri.EscapeDataString(fileName)}"
            + $"&signature={Sign(blobName, fileName, expires)}",
            UriKind.Relative);
    }

    /// <summary>The file of a link made by this instance that has not expired, otherwise null.</summary>
    public Stream? OpenRead(string blobName, string fileName, long expires, string signature)
    {
        var valid = CryptographicOperations.FixedTimeEquals(
            Encoding.ASCII.GetBytes(Sign(blobName, fileName, expires)), Encoding.ASCII.GetBytes(signature));
        if (!valid || clock.GetUtcNow().ToUnixTimeSeconds() >= expires)
        {
            return null;
        }

        var path = PathOf(blobName);
        return File.Exists(path) ? File.OpenRead(path) : null;
    }

    private string Sign(string blobName, string fileName, long expires) =>
        Convert.ToHexString(HMACSHA256.HashData(_key, Encoding.UTF8.GetBytes($"{blobName}\n{fileName}\n{expires}")));

    private string PathOf(string blobName)
    {
        var path = Path.GetFullPath(Path.Combine(_root, blobName));
        return path.StartsWith(_root + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase)
            ? path
            : throw new ArgumentException("The blob name leaves the storage folder.", nameof(blobName));
    }
}
