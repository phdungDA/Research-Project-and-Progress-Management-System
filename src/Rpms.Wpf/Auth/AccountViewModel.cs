using Rpms.Contracts.Auth;
using Rpms.Wpf.Users;

namespace Rpms.Wpf.Auth;

/// <summary>SCR-01 for a signed-in user: own profile and roles, plus user administration for the Admin.</summary>
public sealed class AccountViewModel(CurrentUserResponse user, UserAdminViewModel? users = null)
{
    public string Email => user.Email;

    public string FullName => user.FullName ?? "(no researcher profile)";

    public IReadOnlyList<string> Roles => user.Roles;

    /// <summary>Null for everyone but the Admin (SRS 4.4).</summary>
    public UserAdminViewModel? Users => users;

    public bool IsAdministrator => users is not null;
}
