using CommunityToolkit.Mvvm.ComponentModel;
using Rpms.Contracts.Auth;
using Rpms.Wpf.Api;
using Rpms.Wpf.Auth;

namespace Rpms.Wpf.Shell;

/// <summary>Switches the window between sign-in and the shell, including back to sign-in on a 401.</summary>
public partial class MainViewModel : ObservableObject
{
    private readonly ApiClient _api;

    [ObservableProperty]
    private object? _currentPage;

    public MainViewModel(ApiClient api, SessionStore session)
    {
        _api = api;
        session.Expired += (_, _) => ShowSignIn("Your session has expired. Sign in again.");
        ShowSignIn();
    }

    private void ShowSignIn(string? message = null) => CurrentPage = new LoginViewModel(_api, ShowShell, message);

    private void ShowShell(CurrentUserResponse user) => CurrentPage = new ShellViewModel(_api, user, SignOut);

    private void SignOut()
    {
        _api.SignOut();
        ShowSignIn();
    }
}
