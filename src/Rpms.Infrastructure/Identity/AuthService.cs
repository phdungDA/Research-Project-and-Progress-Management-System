using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Rpms.Application.Auth;
using Rpms.Contracts.Auth;
using Rpms.Infrastructure.Persistence;

namespace Rpms.Infrastructure.Identity;

/// <summary>
/// Sign-in with Identity: lockout after 5 failed attempts for 15 minutes (SRS 4.3, TC-01).
/// Unknown email and wrong password give the same answer so accounts cannot be probed.
/// </summary>
public sealed class AuthService(
    UserManager<AppUser> userManager,
    SignInManager<AppUser> signInManager,
    JwtTokenService tokenService,
    RpmsDbContext db) : IAuthService
{
    public async Task<LoginResult> LoginAsync(LoginRequest request, CancellationToken ct)
    {
        var user = await userManager.FindByEmailAsync(request.Email);
        if (user is null)
        {
            return LoginResult.Fail(LoginFailure.InvalidCredentials);
        }

        var result = await signInManager.CheckPasswordSignInAsync(user, request.Password, lockoutOnFailure: true);
        if (result.IsLockedOut)
        {
            return LoginResult.Fail(LoginFailure.LockedOut);
        }

        if (!result.Succeeded)
        {
            return LoginResult.Fail(LoginFailure.InvalidCredentials);
        }

        var roles = (await userManager.GetRolesAsync(user)).Order().ToList();
        var (token, expiresAt) = tokenService.CreateToken(user, roles);
        var profile = await BuildProfileAsync(user, roles, ct);

        return LoginResult.Success(new LoginResponse(token, "Bearer", expiresAt, profile));
    }

    public async Task<CurrentUserResponse?> GetCurrentUserAsync(int userId, CancellationToken ct)
    {
        var user = await userManager.FindByIdAsync(userId.ToString(System.Globalization.CultureInfo.InvariantCulture));
        if (user is null)
        {
            return null;
        }

        var roles = (await userManager.GetRolesAsync(user)).Order().ToList();
        return await BuildProfileAsync(user, roles, ct);
    }

    private async Task<CurrentUserResponse> BuildProfileAsync(AppUser user, IReadOnlyList<string> roles, CancellationToken ct)
    {
        var researcher = await db.Researchers
            .AsNoTracking()
            .Where(r => r.UserId == user.Id)
            .Select(r => new { r.ResearcherId, r.FullName, r.OrgId })
            .SingleOrDefaultAsync(ct);

        return new CurrentUserResponse(
            user.Id,
            user.Email ?? string.Empty,
            researcher?.FullName,
            researcher?.ResearcherId,
            researcher?.OrgId,
            roles);
    }
}
