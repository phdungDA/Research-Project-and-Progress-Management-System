using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Rpms.Contracts.Auth;
using Rpms.Wpf.Api;

namespace Rpms.Wpf.Shell;

/// <summary>The signed-in layout: role-based menu (from GET /auth/me) and the selected screen.</summary>
public partial class ShellViewModel : ObservableObject
{
    private readonly ApiClient _api;
    private readonly CurrentUserResponse _user;
    private readonly Action _signOut;

    [ObservableProperty]
    private ScreenDefinition? _selectedScreen;

    [ObservableProperty]
    private object? _currentScreen;

    public ShellViewModel(ApiClient api, CurrentUserResponse user, Action signOut)
    {
        _api = api;
        _user = user;
        _signOut = signOut;
        Screens = ScreenCatalog.All.Where(s => s.IsVisibleTo(user.Roles)).ToList();
        SelectedScreen = Screens.FirstOrDefault();
    }

    public IReadOnlyList<ScreenDefinition> Screens { get; }

    public string UserName => _user.FullName ?? _user.Email;

    public string RolesText => string.Join(", ", _user.Roles);

    partial void OnSelectedScreenChanged(ScreenDefinition? value) =>
        CurrentScreen = value?.CreateViewModel(_api, _user);

    [RelayCommand]
    private void SignOut() => _signOut();
}
