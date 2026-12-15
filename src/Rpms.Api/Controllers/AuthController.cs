using System.Globalization;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Rpms.Application.Auth;
using Rpms.Contracts.Auth;
using Rpms.Infrastructure.Identity;

namespace Rpms.Api.Controllers;

/// <summary>SRS 7.2 Auth: POST /auth/login (public), GET /auth/me (every signed-in user).</summary>
[ApiController]
[Route("api/v1/auth")]
[Produces("application/json")]
public sealed class AuthController(IAuthService authService) : ControllerBase
{
    /// <summary>Signs in with email and password and returns a JWT valid for 60 minutes.</summary>
    /// <remarks>Wrong email or password → 401. After 5 failed attempts the account is locked for 15 minutes (TC-01).</remarks>
    [HttpPost("login")]
    [AllowAnonymous]
    [ProducesResponseType<LoginResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status401Unauthorized)]
    public async Task<IActionResult> LoginAsync(LoginRequest request, CancellationToken ct)
    {
        var result = await authService.LoginAsync(request, ct);
        if (result.Succeeded)
        {
            return Ok(result.Response);
        }

        var detail = result.Failure == LoginFailure.LockedOut
            ? "The account is temporarily locked after too many failed sign-in attempts. Try again later."
            : "The email or password is incorrect.";
        return Problem(statusCode: StatusCodes.Status401Unauthorized, title: "Sign-in failed", detail: detail);
    }

    /// <summary>Returns the signed-in user's profile and roles; WPF builds its menus from them.</summary>
    [HttpGet("me")]
    [Authorize]
    [ProducesResponseType<CurrentUserResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    public async Task<IActionResult> MeAsync(CancellationToken ct)
    {
        if (!int.TryParse(User.FindFirst(RpmsClaims.UserId)?.Value, NumberStyles.None, CultureInfo.InvariantCulture, out var userId))
        {
            return Unauthorized();
        }

        var profile = await authService.GetCurrentUserAsync(userId, ct);
        return profile is null ? Unauthorized() : Ok(profile);
    }
}
