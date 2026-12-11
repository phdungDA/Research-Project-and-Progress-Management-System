using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using Rpms.Contracts.Auth;
using Rpms.Domain;
using Rpms.Tests.Infrastructure;

namespace Rpms.Tests.Shared;

/// <summary>A 415 is a ProblemDetails with errorCode and traceId like every other error (SRS 7.1).</summary>
public class UnsupportedMediaTypeTests(RpmsApiFactory factory) : IClassFixture<RpmsApiFactory>
{
    private static async Task AssertUnsupportedAsync(HttpResponseMessage response)
    {
        var text = await response.Content.ReadAsStringAsync();
        Assert.Equal(HttpStatusCode.UnsupportedMediaType, response.StatusCode);
        var body = JsonDocument.Parse(text).RootElement;
        Assert.Equal(ErrorCodes.Validation, body.GetProperty("errorCode").GetString());
        Assert.False(string.IsNullOrEmpty(body.GetProperty("traceId").GetString()));
    }

    [Fact]
    public async Task A_body_that_is_not_json_is_refused_with_an_error_code()
    {
        var client = factory.CreateClient();

        await AssertUnsupportedAsync(await client.PostAsync(
            "/api/v1/auth/login", new StringContent("hello", Encoding.UTF8, "text/plain")));
        await AssertUnsupportedAsync(await client.PostAsync("/api/v1/auth/login", content: null));
    }

    [Fact]
    public async Task An_import_that_is_not_multipart_is_refused_with_an_error_code()
    {
        var client = factory.CreateClient();
        var login = await client.PostAsJsonAsync(
            "/api/v1/auth/login", new LoginRequest(factory.AdminEmail, factory.AdminPassword));
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue(
            "Bearer", (await login.Content.ReadFromJsonAsync<LoginResponse>())!.AccessToken);

        // The [Consumes] constraint rejects this during routing, before any filter or policy of the action runs.
        await AssertUnsupportedAsync(await client.PostAsJsonAsync("/api/v1/proposals/import-xml", new { }));
    }
}
