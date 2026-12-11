using Rpms.Contracts.Auth;

namespace Rpms.Wpf.Auth;

/// <summary>SCR-01 for a signed-in user: own profile and roles. User administration (Admin) is added by module A.</summary>
public sealed class AccountViewModel(CurrentUserResponse user)
{
    public string Email => user.Email;

    public string FullName => user.FullName ?? "(no researcher profile)";

    public IReadOnlyList<string> Roles => user.Roles;
}
