using Rpms.Contracts.Common;
using Rpms.Contracts.Users;

namespace Rpms.Application.Users;

/// <summary>Account administration for the Admin (SRS 7.2, SCR-01). Implemented in Infrastructure on top of ASP.NET Core Identity.</summary>
public interface IUserService
{
    Task<PagedResult<UserResponse>> ListAsync(UserListQuery query, CancellationToken ct);

    /// <summary>Creates an account with its roles; a duplicate email → 400 ERR_VALIDATION on "email".</summary>
    Task<UserResponse> CreateAsync(CreateUserRequest request, CancellationToken ct);

    /// <summary>Replaces the roles of an account. The Admin cannot remove their own ROLE_ADM.</summary>
    Task<UserResponse> UpdateRolesAsync(int userId, UpdateUserRolesRequest request, CancellationToken ct);

    /// <summary>Locks or unlocks an account. The Admin cannot lock their own account.</summary>
    Task<UserResponse> SetLockAsync(int userId, LockUserRequest request, CancellationToken ct);
}
