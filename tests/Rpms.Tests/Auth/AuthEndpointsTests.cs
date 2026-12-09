using Microsoft.IdentityModel.JsonWebTokens;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.DependencyInjection;
using Rpms.Contracts.Auth;
using Rpms.Domain;
using Rpms.Infrastructure.Identity;
using Rpms.Tests.Infrastructure;

namespace Rpms.Tests.Auth;

public class AuthEndpointsTests(RpmsApiFactory factory) : IClassFixture<RpmsApiFactory>
{
    private const string LoginUrl = "/api/v1/auth/login";
    private const string MeUrl = "/api/v1/auth/me";

    [Fact]
    public async Task Login_with_valid_credentials_returns_a_60_minute_jwt_with_roles()
    {
        var client = factory.CreateClient();

        var response = await client.PostAsJsonAsync(LoginUrl, new LoginRequest(factory.AdminEmail, factory.AdminPassword));

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var body = (await response.Content.ReadFromJsonAsync<LoginResponse>())!;
        Assert.Equal("Bearer", body.TokenType);
        Assert.Equal([Roles.Admin], body.User.Roles);

        var token = new JsonWebToken(body.AccessToken);
        Assert.Equal(60, (token.ValidTo - token.ValidFrom).TotalMinutes, precision: 0);
        Assert.Contains(token.Claims, c => c.Type == RpmsClaims.Role && c.Value == Roles.Admin);
    }

    [Fact]
    public async Task Login_with_unknown_email_returns_401()
    {
        var response = await factory.CreateClient().PostAsJsonAsync(LoginUrl, new LoginRequest("nobody@rpms.test", "Wrong123"));

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Fact]
    public async Task Login_with_invalid_body_returns_400_err_validation_with_per_field_errors()
    {
        var response = await factory.CreateClient().PostAsJsonAsync(LoginUrl, new { email = "not-an-email", password = "" });

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        var body = JsonDocument.Parse(await response.Content.ReadAsStringAsync()).RootElement;
        Assert.Equal(ErrorCodes.Validation, body.GetProperty("errorCode").GetString());
        Assert.False(string.IsNullOrEmpty(body.GetProperty("traceId").GetString()));
        Assert.True(body.GetProperty("errors").TryGetProperty("email", out _));
        Assert.True(body.GetProperty("errors").TryGetProperty("password", out _));
    }

    [Fact]
    public async Task Login_with_a_missing_property_returns_400_err_validation()
    {
        var response = await factory.CreateClient().PostAsJsonAsync(LoginUrl, new { email = "a@rpms.test" });

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        var body = JsonDocument.Parse(await response.Content.ReadAsStringAsync()).RootElement;
        Assert.Equal(ErrorCodes.Validation, body.GetProperty("errorCode").GetString());
    }

    /// <summary>TC-01: 5 wrong passwords → 401; the 6th attempt is locked out even with the right password.</summary>
    [Fact]
    public async Task TC01_account_is_locked_after_five_wrong_passwords()
    {
        var email = $"lock-{Guid.NewGuid():N}@rpms.test";
        const string password = "Correct123";
        await CreateUserAsync(email, password, Roles.Researcher);
        var client = factory.CreateClient();

        for (var attempt = 1; attempt <= 5; attempt++)
        {
            var wrong = await client.PostAsJsonAsync(LoginUrl, new LoginRequest(email, "Wrong1234"));
            Assert.Equal(HttpStatusCode.Unauthorized, wrong.StatusCode);
        }

        var sixth = await client.PostAsJsonAsync(LoginUrl, new LoginRequest(email, password));

        Assert.Equal(HttpStatusCode.Unauthorized, sixth.StatusCode);
        Assert.Contains("locked", await sixth.Content.ReadAsStringAsync(), StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task Me_without_token_returns_401()
    {
        var response = await factory.CreateClient().GetAsync(MeUrl);

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Fact]
    public async Task Me_with_token_returns_the_signed_in_user()
    {
        var client = factory.CreateClient();
        var login = await (await client.PostAsJsonAsync(LoginUrl, new LoginRequest(factory.AdminEmail, factory.AdminPassword)))
            .Content.ReadFromJsonAsync<LoginResponse>();
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", login!.AccessToken);

        var me = await client.GetFromJsonAsync<CurrentUserResponse>(MeUrl);

        Assert.Equal(factory.AdminEmail, me!.Email);
        Assert.Equal([Roles.Admin], me.Roles);
        Assert.Null(me.ResearcherId);
    }

    [Fact]
    public async Task Six_roles_exist_after_startup()
    {
        await using var scope = factory.Services.CreateAsyncScope();
        var roleManager = scope.ServiceProvider.GetRequiredService<RoleManager<AppRole>>();

        foreach (var role in Roles.All)
        {
            Assert.True(await roleManager.RoleExistsAsync(role), role);
        }
    }

    [Fact]
    public async Task Swagger_ui_and_openapi_document_with_bearer_scheme_are_served()
    {
        var client = factory.CreateClient();

        var ui = await client.GetAsync("/swagger/index.html");
        var document = await client.GetStringAsync("/openapi/v1.json");

        Assert.Equal(HttpStatusCode.OK, ui.StatusCode);
        Assert.Contains("\"bearer\"", document, StringComparison.Ordinal);
        Assert.Contains("/api/v1/auth/login", document, StringComparison.Ordinal);
    }

    private async Task CreateUserAsync(string email, string password, string role)
    {
        await using var scope = factory.Services.CreateAsyncScope();
        var users = scope.ServiceProvider.GetRequiredService<UserManager<AppUser>>();
        var user = new AppUser { UserName = email, Email = email, EmailConfirmed = true };
        Assert.True((await users.CreateAsync(user, password)).Succeeded);
        Assert.True((await users.AddToRoleAsync(user, role)).Succeeded);
    }
}
