using System.Net;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Serialization;
using Rpms.Contracts.Auth;

namespace Rpms.Wpf.Api;

/// <summary>
/// The only way WPF talks to the API (AGENTS.md section 11). Paths are relative to /api/v1/, for example
/// "calls?page=1". Every failure is an <see cref="ApiException"/>; a 401 also ends the session.
/// </summary>
public sealed partial class ApiClient
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web)
    {
        Converters = { new JsonStringEnumConverter(JsonNamingPolicy.SnakeCaseUpper) },
    };

    private readonly HttpClient _http;
    private readonly SessionStore _session;

    public ApiClient(HttpClient http, Uri apiBaseUrl, SessionStore session)
    {
        _http = http;
        _http.BaseAddress = new Uri(apiBaseUrl, "api/v1/");
        _session = session;
    }

    /// <summary>POST /auth/login then GET /auth/me; the session starts only when both succeed.</summary>
    public async Task<CurrentUserResponse> SignInAsync(string email, string password, CancellationToken ct = default)
    {
        _session.Clear();

        using var loginRequest = Request(HttpMethod.Post, "auth/login", new LoginRequest(email, password));
        using var loginResponse = await SendAsync(loginRequest, ct);
        var login = await ReadAsync<LoginResponse>(loginResponse, ct);

        using var meRequest = Request(HttpMethod.Get, "auth/me");
        meRequest.Headers.Authorization = new AuthenticationHeaderValue("Bearer", login.AccessToken);
        using var meResponse = await SendAsync(meRequest, ct);
        var user = await ReadAsync<CurrentUserResponse>(meResponse, ct);

        _session.Start(login.AccessToken, user);
        return user;
    }

    public void SignOut() => _session.Clear();

    public Task<T> GetAsync<T>(string path, CancellationToken ct = default) =>
        SendForAsync<T>(HttpMethod.Get, path, null, ct);

    public Task<T> PostAsync<T>(string path, object? body = null, CancellationToken ct = default) =>
        SendForAsync<T>(HttpMethod.Post, path, body, ct);

    public Task<T> PutAsync<T>(string path, object? body = null, CancellationToken ct = default) =>
        SendForAsync<T>(HttpMethod.Put, path, body, ct);

    public Task<T> PatchAsync<T>(string path, object? body = null, CancellationToken ct = default) =>
        SendForAsync<T>(HttpMethod.Patch, path, body, ct);

    /// <summary>For calls without a response body (204) or whose body is not needed.</summary>
    public async Task SendAsync(HttpMethod method, string path, object? body = null, CancellationToken ct = default)
    {
        using var request = Request(method, path, body);
        using var response = await SendAsync(request, ct);
    }

    /// <summary>
    /// Sends any request (multipart upload, file download) with the session token and the common error handling.
    /// The caller disposes the successful response.
    /// </summary>
    public async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct = default)
    {
        var sessionToken = request.Headers.Authorization is null ? _session.Token : null;
        if (sessionToken is not null)
        {
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", sessionToken);
        }

        HttpResponseMessage response;
        try
        {
            response = await _http.SendAsync(request, ct);
        }
        catch (HttpRequestException ex)
        {
            throw new ApiException(0, $"Cannot reach the server at {_http.BaseAddress}. Check the connection and try again.", ex);
        }
        catch (TaskCanceledException ex) when (!ct.IsCancellationRequested)
        {
            throw new ApiException(0, "The server took too long to answer. Try again.", ex);
        }

        if (response.IsSuccessStatusCode)
        {
            return response;
        }

        using (response)
        {
            var error = await ApiException.FromResponseAsync(response, ct);
            if (response.StatusCode == HttpStatusCode.Unauthorized && sessionToken is not null)
            {
                _session.Expire(sessionToken);
            }

            throw error;
        }
    }

    private async Task<T> SendForAsync<T>(HttpMethod method, string path, object? body, CancellationToken ct)
    {
        using var request = Request(method, path, body);
        using var response = await SendAsync(request, ct);
        return await ReadAsync<T>(response, ct);
    }

    private static HttpRequestMessage Request(HttpMethod method, string path, object? body = null) =>
        new(method, path.TrimStart('/'))
        {
            Content = body is null ? null : JsonContent.Create(body, body.GetType(), options: Json),
        };

    private static async Task<T> ReadAsync<T>(HttpResponseMessage response, CancellationToken ct)
    {
        try
        {
            return await response.Content.ReadFromJsonAsync<T>(Json, ct)
                ?? throw new ApiException((int)response.StatusCode, "The server returned an empty response.");
        }
        catch (Exception ex) when (ex is JsonException or NotSupportedException)
        {
            throw new ApiException((int)response.StatusCode, "The server returned an unexpected response. Check ApiBaseUrl.", ex);
        }
    }
}
