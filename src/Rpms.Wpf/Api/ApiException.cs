using System.Net.Http;
using System.Text.Json;

namespace Rpms.Wpf.Api;

/// <summary>One entry of <c>errors[]</c> in ERR_XML_SCHEMA_INVALID (SRS 7.1).</summary>
public sealed record XmlError(int Line, int Column, string Message);

/// <summary>
/// A failed API call, read from the ProblemDetails body (RFC 9457, AGENTS.md section 7).
/// <see cref="Exception.Message"/> is safe to show to the user. <see cref="StatusCode"/> is 0 when no response arrived.
/// </summary>
public sealed class ApiException : Exception
{
    private static readonly IReadOnlyDictionary<string, string[]> NoFieldErrors = new Dictionary<string, string[]>();

    public ApiException(int statusCode, string message, Exception? inner = null)
        : base(message, inner)
    {
        StatusCode = statusCode;
    }

    public int StatusCode { get; }

    public string? ErrorCode { get; private init; }

    public string? TraceId { get; private init; }

    /// <summary>Per-field messages of ERR_VALIDATION; keys are the camelCase field names of the request.</summary>
    public IReadOnlyDictionary<string, string[]> FieldErrors { get; private init; } = NoFieldErrors;

    public IReadOnlyList<XmlError> XmlErrors { get; private init; } = [];

    public static async Task<ApiException> FromResponseAsync(HttpResponseMessage response, CancellationToken ct)
    {
        var status = (int)response.StatusCode;
        var body = await response.Content.ReadAsStringAsync(ct);
        return Parse(status, body);
    }

    private static ApiException Parse(int status, string body)
    {
        try
        {
            using var document = JsonDocument.Parse(body);
            var root = document.RootElement;
            if (root.ValueKind != JsonValueKind.Object)
            {
                return new ApiException(status, DefaultMessage(status));
            }

            var fields = new Dictionary<string, string[]>(StringComparer.OrdinalIgnoreCase);
            var xml = new List<XmlError>();
            if (root.TryGetProperty("errors", out var errors))
            {
                if (errors.ValueKind == JsonValueKind.Object)
                {
                    foreach (var field in errors.EnumerateObject())
                    {
                        fields[field.Name] = field.Value.Deserialize<string[]>() ?? [];
                    }
                }
                else if (errors.ValueKind == JsonValueKind.Array)
                {
                    xml.AddRange(errors.Deserialize<List<XmlError>>(JsonSerializerOptions.Web) ?? []);
                }
            }

            var message = fields.Count > 0
                ? string.Join(Environment.NewLine, fields.Values.SelectMany(m => m))
                : Text(root, "detail") ?? Text(root, "title") ?? DefaultMessage(status);

            return new ApiException(status, message)
            {
                ErrorCode = Text(root, "errorCode"),
                TraceId = Text(root, "traceId"),
                FieldErrors = fields,
                XmlErrors = xml,
            };
        }
        catch (JsonException)
        {
            return new ApiException(status, DefaultMessage(status));
        }
    }

    private static string? Text(JsonElement root, string name) =>
        root.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.String ? value.GetString() : null;

    private static string DefaultMessage(int status) => status switch
    {
        401 => "You are not signed in or your session has expired.",
        403 => "You do not have permission to do this.",
        404 => "The record was not found.",
        _ => $"The server returned an error (HTTP {status}).",
    };
}
