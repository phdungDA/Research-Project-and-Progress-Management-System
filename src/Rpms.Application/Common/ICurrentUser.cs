namespace Rpms.Application.Common;

/// <summary>The signed-in caller, read from the JWT. Services use it instead of touching HttpContext.</summary>
public interface ICurrentUser
{
    bool IsAuthenticated { get; }

    /// <summary>Id of the AppUser; throws when nobody is signed in.</summary>
    int UserId { get; }

    string? Email { get; }

    IReadOnlyCollection<string> Roles { get; }

    bool IsInRole(string role);
}
