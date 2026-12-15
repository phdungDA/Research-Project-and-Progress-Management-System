using System.IO;
using System.Text.Json;

namespace Rpms.Wpf.Configuration;

/// <summary>Settings read from appsettings.json next to the executable (SRS 4.1, 4.2).</summary>
public sealed record AppSettings(Uri ApiBaseUrl)
{
    private const string FileName = "appsettings.json";

    private sealed record FileModel(string? ApiBaseUrl);

    /// <summary>Throws <see cref="InvalidOperationException"/> with a readable message when the file is unusable.</summary>
    public static AppSettings Load()
    {
        var path = Path.Combine(AppContext.BaseDirectory, FileName);
        FileModel? model;
        try
        {
            model = JsonSerializer.Deserialize<FileModel>(File.ReadAllText(path), JsonSerializerOptions.Web);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException)
        {
            throw new InvalidOperationException($"Cannot read {path}: {ex.Message}", ex);
        }

        // The trailing slash keeps a path in the base URL (https://host/app/) when relative URIs are resolved.
        var url = model?.ApiBaseUrl?.Trim().TrimEnd('/') + "/";
        if (!Uri.TryCreate(url, UriKind.Absolute, out var baseUrl)
            || (baseUrl.Scheme != Uri.UriSchemeHttp && baseUrl.Scheme != Uri.UriSchemeHttps))
        {
            throw new InvalidOperationException($"ApiBaseUrl in {path} must be an absolute http or https URL.");
        }

        return new AppSettings(baseUrl);
    }
}
