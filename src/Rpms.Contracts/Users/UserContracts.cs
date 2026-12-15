using Rpms.Contracts.Common;

namespace Rpms.Contracts.Users;

/// <summary>Query of GET /api/v1/users: paging and search from <see cref="ListQuery"/> (search matches the email or the researcher name).</summary>
public class UserListQuery : ListQuery
{
    /// <summary>Only accounts holding this role, for example ROLE_REV.</summary>
    public string? Role { get; set; }

    /// <summary>true = only locked accounts, false = only active accounts.</summary>
    public bool? IsLocked { get; set; }
}

/// <summary>One account in the administration list (SCR-01).</summary>
public sealed record UserResponse(
    int UserId,
    string Email,
    string? FullName,
    int? ResearcherId,
    int? OrgId,
    IReadOnlyList<string> Roles,
    bool IsLocked);

/// <summary>Body of POST /api/v1/users. The password follows SRS 4.3 (8+ characters, upper case, lower case, digit).</summary>
public sealed record CreateUserRequest(string Email, string Password, IReadOnlyList<string> Roles);

/// <summary>Body of PUT /api/v1/users/{id}/roles: the complete new set of roles (replaces the old one).</summary>
public sealed record UpdateUserRolesRequest(IReadOnlyList<string> Roles);

/// <summary>Body of PATCH /api/v1/users/{id}/lock: true locks the account, false unlocks it.</summary>
public sealed record LockUserRequest(bool Locked);
