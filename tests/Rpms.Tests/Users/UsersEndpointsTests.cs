using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text.Json;
using Rpms.Contracts.Auth;
using Rpms.Contracts.Common;
using Rpms.Contracts.Users;
using Rpms.Domain;
using Rpms.Tests.Infrastructure;

namespace Rpms.Tests.Users;

/// <summary>GET /users, POST /users, PUT /users/{id}/roles, PATCH /users/{id}/lock (SRS 7.2, SCR-01).</summary>
public class UsersEndpointsTests(RpmsApiFactory factory) : IClassFixture<RpmsApiFactory>
{
    private const string UsersUrl = "/api/v1/users";
    private const string LoginUrl = "/api/v1/auth/login";

    private static string NewPassword() => $"Aa1{Convert.ToHexString(RandomNumberGenerator.GetBytes(8))}";

    private static string NewEmail() => $"u-{Guid.NewGuid():N}@rpms.test";

    private async Task<HttpClient> SignInAsync(string email, string password)
    {
        var client = factory.CreateClient();
        var response = await client.PostAsJsonAsync(LoginUrl, new LoginRequest(email, password));
        response.EnsureSuccessStatusCode();
        var login = (await response.Content.ReadFromJsonAsync<LoginResponse>())!;
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", login.AccessToken);
        return client;
    }

    private Task<HttpClient> AdminAsync() => SignInAsync(factory.AdminEmail, factory.AdminPassword);

    private static async Task<UserResponse> CreateAsync(HttpClient admin, string email, string password, params string[] roles)
    {
        var response = await admin.PostAsJsonAsync(UsersUrl, new CreateUserRequest(email, password, roles));
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        return (await response.Content.ReadFromJsonAsync<UserResponse>())!;
    }

    [Fact]
    public async Task Create_returns_201_with_location_and_the_new_account_can_sign_in()
    {
        var admin = await AdminAsync();
        var email = NewEmail();
        var password = NewPassword();

        var response = await admin.PostAsJsonAsync(UsersUrl, new CreateUserRequest(email, password, [Roles.Researcher, Roles.Reviewer]));

        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        var created = (await response.Content.ReadFromJsonAsync<UserResponse>())!;
        Assert.Equal($"/api/v1/users/{created.UserId}", response.Headers.Location!.OriginalString);
        Assert.Equal(email, created.Email);
        Assert.Equal([Roles.Researcher, Roles.Reviewer], created.Roles);
        Assert.False(created.IsLocked);

        var signedIn = await SignInAsync(email, password);
        var me = await signedIn.GetFromJsonAsync<CurrentUserResponse>("/api/v1/auth/me");
        Assert.Equal([Roles.Researcher, Roles.Reviewer], me!.Roles);
    }

    [Fact]
    public async Task Create_with_a_duplicate_email_returns_400_on_the_email_field()
    {
        var admin = await AdminAsync();
        var email = NewEmail();
        await CreateAsync(admin, email, NewPassword(), Roles.Researcher);

        var response = await admin.PostAsJsonAsync(UsersUrl, new CreateUserRequest(email, NewPassword(), [Roles.Researcher]));

        await AssertValidationAsync(response, "email");
    }

    [Theory]
    [InlineData("short1A", "password")]
    [InlineData("alllowercase1", "password")]
    [InlineData("ALLUPPERCASE1", "password")]
    [InlineData("NoDigitsHere", "password")]
    public async Task Create_with_a_weak_password_returns_400(string password, string field)
    {
        var admin = await AdminAsync();

        var response = await admin.PostAsJsonAsync(UsersUrl, new CreateUserRequest(NewEmail(), password, [Roles.Researcher]));

        await AssertValidationAsync(response, field);
    }

    [Fact]
    public async Task Create_with_bad_email_or_unknown_or_empty_roles_returns_400()
    {
        var admin = await AdminAsync();

        await AssertValidationAsync(
            await admin.PostAsJsonAsync(UsersUrl, new CreateUserRequest("not-an-email", NewPassword(), [Roles.Researcher])), "email");
        await AssertValidationAsync(
            await admin.PostAsJsonAsync(UsersUrl, new CreateUserRequest(NewEmail(), NewPassword(), ["ROLE_BOSS"])), "roles");
        await AssertValidationAsync(
            await admin.PostAsJsonAsync(UsersUrl, new CreateUserRequest(NewEmail(), NewPassword(), [])), "roles");
        await AssertValidationAsync(
            await admin.PostAsJsonAsync(UsersUrl, new CreateUserRequest(NewEmail(), NewPassword(), [Roles.Reviewer, Roles.Reviewer])), "roles");
    }

    [Fact]
    public async Task Create_with_missing_properties_or_a_padded_duplicate_email_returns_400()
    {
        var admin = await AdminAsync();
        var email = NewEmail();
        await CreateAsync(admin, email, NewPassword(), Roles.Researcher);

        await AssertValidationAsync(await admin.PostAsJsonAsync(UsersUrl, new { email = NewEmail() }), "password");
        await AssertValidationAsync(await admin.PostAsJsonAsync(UsersUrl, new { email = NewEmail(), password = NewPassword() }), "roles");
        await AssertValidationAsync(
            await admin.PostAsJsonAsync(UsersUrl, new CreateUserRequest(email.ToUpperInvariant(), NewPassword(), [Roles.Researcher])), "email");
        await AssertValidationAsync(
            await admin.PostAsJsonAsync(UsersUrl, new CreateUserRequest($" {email} ", NewPassword(), [Roles.Researcher])), "email");
    }

    [Fact]
    public async Task Roles_and_lock_with_a_missing_body_property_return_400_and_a_non_numeric_id_returns_404()
    {
        var admin = await AdminAsync();
        var user = await CreateAsync(admin, NewEmail(), NewPassword(), Roles.Researcher);

        await AssertValidationAsync(await admin.PutAsJsonAsync($"{UsersUrl}/{user.UserId}/roles", new { }), "roles");
        Assert.Equal(HttpStatusCode.NotFound, (await admin.PatchAsJsonAsync($"{UsersUrl}/abc/lock", new LockUserRequest(true))).StatusCode);
    }

    [Fact]
    public async Task List_filters_by_role_search_and_lock_state_and_pages()
    {
        var admin = await AdminAsync();
        var tag = Guid.NewGuid().ToString("N")[..8];
        var reviewer = await CreateAsync(admin, $"list-{tag}-rev@rpms.test", NewPassword(), Roles.Reviewer);
        await CreateAsync(admin, $"list-{tag}-res@rpms.test", NewPassword(), Roles.Researcher);
        await admin.PatchAsJsonAsync($"{UsersUrl}/{reviewer.UserId}/lock", new LockUserRequest(true));

        var bySearch = (await admin.GetFromJsonAsync<PagedResult<UserResponse>>($"{UsersUrl}?search=list-{tag}&sortBy=email"))!;
        var byRole = (await admin.GetFromJsonAsync<PagedResult<UserResponse>>($"{UsersUrl}?search=list-{tag}&role={Roles.Reviewer}"))!;
        var locked = (await admin.GetFromJsonAsync<PagedResult<UserResponse>>($"{UsersUrl}?search=list-{tag}&isLocked=true"))!;
        var active = (await admin.GetFromJsonAsync<PagedResult<UserResponse>>($"{UsersUrl}?search=list-{tag}&isLocked=false"))!;
        var paged = (await admin.GetFromJsonAsync<PagedResult<UserResponse>>($"{UsersUrl}?search=list-{tag}&pageSize=1&page=2"))!;

        Assert.Equal(2, bySearch.TotalCount);
        Assert.Equal(reviewer.UserId, Assert.Single(byRole.Items).UserId);
        Assert.True(Assert.Single(locked.Items).IsLocked);
        Assert.False(Assert.Single(active.Items).IsLocked);
        Assert.Single(paged.Items);
        Assert.Equal(2, paged.TotalPages);
    }

    [Fact]
    public async Task List_with_invalid_paging_or_role_returns_400()
    {
        var admin = await AdminAsync();

        await AssertValidationAsync(await admin.GetAsync($"{UsersUrl}?pageSize=1000"), "pageSize");
        await AssertValidationAsync(await admin.GetAsync($"{UsersUrl}?role=ROLE_BOSS"), "role");
    }

    [Fact]
    public async Task Update_roles_replaces_the_whole_set()
    {
        var admin = await AdminAsync();
        var user = await CreateAsync(admin, NewEmail(), NewPassword(), Roles.Researcher);

        var response = await admin.PutAsJsonAsync($"{UsersUrl}/{user.UserId}/roles", new UpdateUserRolesRequest([Roles.PrincipalInvestigator, Roles.Committee]));

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var updated = (await response.Content.ReadFromJsonAsync<UserResponse>())!;
        Assert.Equal([Roles.Committee, Roles.PrincipalInvestigator], updated.Roles);
    }

    [Fact]
    public async Task Update_roles_of_an_unknown_user_returns_404()
    {
        var admin = await AdminAsync();

        var response = await admin.PutAsJsonAsync($"{UsersUrl}/999999/roles", new UpdateUserRolesRequest([Roles.Researcher]));

        await AssertProblemAsync(response, HttpStatusCode.NotFound, ErrorCodes.NotFound);
    }

    [Fact]
    public async Task The_admin_cannot_remove_their_own_admin_role_or_lock_themselves()
    {
        var admin = await AdminAsync();
        var self = (await admin.GetFromJsonAsync<CurrentUserResponse>("/api/v1/auth/me"))!;

        var roles = await admin.PutAsJsonAsync($"{UsersUrl}/{self.UserId}/roles", new UpdateUserRolesRequest([Roles.Researcher]));
        var @lock = await admin.PatchAsJsonAsync($"{UsersUrl}/{self.UserId}/lock", new LockUserRequest(true));

        await AssertProblemAsync(roles, HttpStatusCode.Forbidden, ErrorCodes.ForbiddenResource);
        await AssertProblemAsync(@lock, HttpStatusCode.Forbidden, ErrorCodes.ForbiddenResource);
    }

    [Fact]
    public async Task Lock_blocks_sign_in_and_unlock_restores_it()
    {
        var admin = await AdminAsync();
        var email = NewEmail();
        var password = NewPassword();
        var user = await CreateAsync(admin, email, password, Roles.Researcher);
        var anonymous = factory.CreateClient();

        var locked = await admin.PatchAsJsonAsync($"{UsersUrl}/{user.UserId}/lock", new LockUserRequest(true));
        var blocked = await anonymous.PostAsJsonAsync(LoginUrl, new LoginRequest(email, password));
        var unlocked = await admin.PatchAsJsonAsync($"{UsersUrl}/{user.UserId}/lock", new LockUserRequest(false));
        var restored = await anonymous.PostAsJsonAsync(LoginUrl, new LoginRequest(email, password));

        Assert.True((await locked.Content.ReadFromJsonAsync<UserResponse>())!.IsLocked);
        Assert.Equal(HttpStatusCode.Unauthorized, blocked.StatusCode);
        Assert.False((await unlocked.Content.ReadFromJsonAsync<UserResponse>())!.IsLocked);
        Assert.Equal(HttpStatusCode.OK, restored.StatusCode);
    }

    [Fact]
    public async Task Unlock_clears_a_lockout_caused_by_failed_attempts()
    {
        var admin = await AdminAsync();
        var email = NewEmail();
        var password = NewPassword();
        var user = await CreateAsync(admin, email, password, Roles.Researcher);
        var anonymous = factory.CreateClient();
        for (var i = 0; i < 5; i++)
        {
            await anonymous.PostAsJsonAsync(LoginUrl, new LoginRequest(email, "Wrong1234"));
        }

        var listed = (await admin.GetFromJsonAsync<PagedResult<UserResponse>>($"{UsersUrl}?search={email}"))!;
        await admin.PatchAsJsonAsync($"{UsersUrl}/{user.UserId}/lock", new LockUserRequest(false));
        var restored = await anonymous.PostAsJsonAsync(LoginUrl, new LoginRequest(email, password));

        Assert.True(Assert.Single(listed.Items).IsLocked);
        Assert.Equal(HttpStatusCode.OK, restored.StatusCode);
    }

    /// <summary>SRS 4.4: account administration is Full for the Admin and "—" for every other role.</summary>
    [Theory]
    [InlineData(Roles.Researcher)]
    [InlineData(Roles.PrincipalInvestigator)]
    [InlineData(Roles.Reviewer)]
    [InlineData(Roles.ResearchOffice)]
    [InlineData(Roles.Committee)]
    public async Task Every_endpoint_returns_403_for_a_non_admin_role(string role)
    {
        var admin = await AdminAsync();
        var email = NewEmail();
        var password = NewPassword();
        var target = await CreateAsync(admin, NewEmail(), NewPassword(), Roles.Researcher);
        await CreateAsync(admin, email, password, role);
        var client = await SignInAsync(email, password);

        Assert.Equal(HttpStatusCode.Forbidden, (await client.GetAsync(UsersUrl)).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden,
            (await client.PostAsJsonAsync(UsersUrl, new CreateUserRequest(NewEmail(), NewPassword(), [Roles.Researcher]))).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden,
            (await client.PutAsJsonAsync($"{UsersUrl}/{target.UserId}/roles", new UpdateUserRolesRequest([Roles.Admin]))).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden,
            (await client.PatchAsJsonAsync($"{UsersUrl}/{target.UserId}/lock", new LockUserRequest(true))).StatusCode);
    }

    [Fact]
    public async Task Every_endpoint_returns_401_without_a_token()
    {
        var client = factory.CreateClient();

        Assert.Equal(HttpStatusCode.Unauthorized, (await client.GetAsync(UsersUrl)).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized,
            (await client.PostAsJsonAsync(UsersUrl, new CreateUserRequest(NewEmail(), NewPassword(), [Roles.Researcher]))).StatusCode);
    }

    private static async Task AssertValidationAsync(HttpResponseMessage response, string field)
    {
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        var body = JsonDocument.Parse(await response.Content.ReadAsStringAsync()).RootElement;
        Assert.Equal(ErrorCodes.Validation, body.GetProperty("errorCode").GetString());
        Assert.True(body.GetProperty("errors").TryGetProperty(field, out _), $"errors has no '{field}'");
    }

    private static async Task AssertProblemAsync(HttpResponseMessage response, HttpStatusCode status, string errorCode)
    {
        Assert.Equal(status, response.StatusCode);
        var body = JsonDocument.Parse(await response.Content.ReadAsStringAsync()).RootElement;
        Assert.Equal(errorCode, body.GetProperty("errorCode").GetString());
    }
}
