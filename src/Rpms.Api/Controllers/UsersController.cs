using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Rpms.Api.Authorization;
using Rpms.Application.Users;
using Rpms.Contracts.Common;
using Rpms.Contracts.Users;

namespace Rpms.Api.Controllers;

/// <summary>SRS 7.2 Auth &amp; Users: account administration, Admin only (SCR-01).</summary>
[ApiController]
[Route("api/v1/users")]
[Authorize(Policy = Policies.ManageUsers)]
[Produces("application/json")]
[ProducesResponseType<ProblemDetails>(StatusCodes.Status401Unauthorized)]
[ProducesResponseType<ProblemDetails>(StatusCodes.Status403Forbidden)]
public sealed class UsersController(IUserService users) : ControllerBase
{
    /// <summary>Lists accounts with their roles; filter by role or lock state, search by email or name.</summary>
    [HttpGet]
    [ProducesResponseType<PagedResult<UserResponse>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> ListAsync([FromQuery] UserListQuery query, CancellationToken ct) =>
        Ok(await users.ListAsync(query, ct));

    /// <summary>Creates an account with an initial password and at least one role.</summary>
    /// <remarks>A duplicate email or a weak password → 400 ERR_VALIDATION.</remarks>
    [HttpPost]
    [ProducesResponseType<UserResponse>(StatusCodes.Status201Created)]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest)]
    public async Task<IActionResult> CreateAsync(CreateUserRequest request, CancellationToken ct)
    {
        var created = await users.CreateAsync(request, ct);
        return Created($"/api/v1/users/{created.UserId}", created);
    }

    /// <summary>Replaces the roles of an account (the Admin cannot drop their own ROLE_ADM).</summary>
    [HttpPut("{id:int}/roles")]
    [ProducesResponseType<UserResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> UpdateRolesAsync(int id, UpdateUserRolesRequest request, CancellationToken ct) =>
        Ok(await users.UpdateRolesAsync(id, request, ct));

    /// <summary>Locks (<c>locked: true</c>) or unlocks an account; the Admin cannot lock themselves.</summary>
    [HttpPatch("{id:int}/lock")]
    [ProducesResponseType<UserResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> LockAsync(int id, LockUserRequest request, CancellationToken ct) =>
        Ok(await users.SetLockAsync(id, request, ct));
}
