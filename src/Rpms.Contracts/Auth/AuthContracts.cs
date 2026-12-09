using System.ComponentModel.DataAnnotations;

namespace Rpms.Contracts.Auth;

/// <summary>Body of POST /api/v1/auth/login.</summary>
public sealed record LoginRequest(
    [Required, EmailAddress, MaxLength(256)] string Email,
    [Required, MaxLength(128)] string Password);

/// <summary>Response of POST /api/v1/auth/login: a JWT valid for 60 minutes (no refresh token, SRS 4.3).</summary>
public sealed record LoginResponse(
    string AccessToken,
    string TokenType,
    DateTime ExpiresAt,
    CurrentUserResponse User);

/// <summary>Response of GET /api/v1/auth/me; WPF builds its menus from Roles (SRS 4.4).</summary>
public sealed record CurrentUserResponse(
    int UserId,
    string Email,
    string? FullName,
    int? ResearcherId,
    int? OrgId,
    IReadOnlyList<string> Roles);
