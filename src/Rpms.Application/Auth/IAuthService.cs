using Rpms.Contracts.Auth;

namespace Rpms.Application.Auth;

/// <summary>Sign-in and current-user lookup (SRS 7.2 Auth). Implemented in Infrastructure with ASP.NET Core Identity.</summary>
public interface IAuthService
{
    Task<LoginResult> LoginAsync(LoginRequest request, CancellationToken ct);

    Task<CurrentUserResponse?> GetCurrentUserAsync(int userId, CancellationToken ct);
}

public enum LoginFailure
{
    InvalidCredentials,
    LockedOut,
}

public sealed record LoginResult(LoginResponse? Response, LoginFailure? Failure)
{
    public bool Succeeded => Response is not null;

    public static LoginResult Success(LoginResponse response) => new(response, null);

    public static LoginResult Fail(LoginFailure failure) => new(null, failure);
}
