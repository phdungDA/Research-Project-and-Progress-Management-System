using System.ComponentModel.DataAnnotations;
using System.Windows;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Rpms.Contracts.Common;
using Rpms.Contracts.Users;
using Rpms.Wpf.Api;
using Rpms.Wpf.Common;

namespace Rpms.Wpf.Users;

/// <summary>An entry of a filter box; a null value means "no filter".</summary>
public sealed record FilterOption(string Label, string? Value);

/// <summary>
/// SCR-01 user administration (Admin only): GET/POST /users, PUT /users/{id}/roles, PATCH /users/{id}/lock.
/// Search, filters, sorting and paging all run on the server.
/// </summary>
public partial class UserAdminViewModel : ValidatableViewModel
{
    public const int PageSize = 20;

    private readonly ApiClient _api;
    private readonly int _currentUserId;
    private readonly Func<string, bool> _confirm;
    private int _loadNumber;

    [ObservableProperty]
    private IReadOnlyList<UserResponse> _users = [];

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasSelection), nameof(SelectedTitle), nameof(LockButtonText), nameof(CanChangeLock))]
    private UserResponse? _selectedUser;

    [ObservableProperty]
    private string _search = string.Empty;

    [ObservableProperty]
    private FilterOption _roleFilter;

    [ObservableProperty]
    private FilterOption _statusFilter;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(PageText))]
    [NotifyCanExecuteChangedFor(nameof(PreviousPageCommand), nameof(NextPageCommand))]
    private int _page = 1;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(PageText))]
    [NotifyCanExecuteChangedFor(nameof(PreviousPageCommand), nameof(NextPageCommand))]
    private int _totalPages;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(PageText))]
    private int _totalCount;

    [ObservableProperty]
    private string _newEmail = string.Empty;

    [ObservableProperty]
    private string? _message;

    [ObservableProperty]
    private bool _isError;

    public UserAdminViewModel(ApiClient api, int currentUserId, Func<string, bool>? confirm = null)
    {
        _api = api;
        _currentUserId = currentUserId;
        _confirm = confirm ?? (question => MessageBox.Show(
            question, "RPMS", MessageBoxButton.YesNo, MessageBoxImage.Question) == MessageBoxResult.Yes);

        RoleFilters = [new("All roles", null), .. RoleChoice.CreateAll().Select(r => new FilterOption(r.Label, r.Name))];
        StatusFilters = [new("All accounts", null), new("Active", "false"), new("Locked", "true")];
        _roleFilter = RoleFilters[0];
        _statusFilter = StatusFilters[0];
    }

    /// <summary>Raised after an account is created, so the view can empty its PasswordBox.</summary>
    public event EventHandler? PasswordReset;

    /// <summary>The column the server sorts by: "email" or "fullName".</summary>
    public string SortBy { get; private set; } = "email";

    public bool SortDescending { get; private set; }

    public IReadOnlyList<FilterOption> RoleFilters { get; }

    public IReadOnlyList<FilterOption> StatusFilters { get; }

    /// <summary>Roles of the selected account, edited before "Save roles".</summary>
    public IReadOnlyList<RoleChoice> EditRoles { get; } = RoleChoice.CreateAll();

    public IReadOnlyList<RoleChoice> NewRoles { get; } = RoleChoice.CreateAll();

    /// <summary>Set by the view, because PasswordBox.Password cannot be bound.</summary>
    public string NewPassword { get; set; } = string.Empty;

    public bool HasSelection => SelectedUser is not null;

    public string SelectedTitle => SelectedUser?.Email ?? "Select an account in the list.";

    public string LockButtonText => SelectedUser is { IsLocked: true } ? "Unlock account" : "Lock account";

    /// <summary>The Admin cannot lock their own account; the API refuses it too.</summary>
    public bool CanChangeLock => SelectedUser is not null && SelectedUser.UserId != _currentUserId;

    public string PageText => $"Page {Page} of {Math.Max(TotalPages, 1)} · Accounts: {TotalCount}";

    partial void OnSelectedUserChanged(UserResponse? value)
    {
        foreach (var role in EditRoles)
        {
            role.IsSelected = value?.Roles.Contains(role.Name) == true;
        }

        SetErrors(nameof(EditRoles));
    }

    partial void OnNewEmailChanged(string value) => SetErrors(nameof(NewEmail));

    /// <summary>Called by the grid when a column header is clicked: "email" or "fullName".</summary>
    public Task SortAsync(string sortBy, bool descending)
    {
        (SortBy, SortDescending, Page) = (sortBy, descending, 1);
        return RunAsync(LoadAsync);
    }

    [RelayCommand]
    private Task RefreshAsync() => RunAsync(LoadAsync);

    /// <summary>Applies the search text and the filters from the first page.</summary>
    [RelayCommand]
    private Task SearchUsersAsync()
    {
        Page = 1;
        return RunAsync(LoadAsync);
    }

    [RelayCommand(CanExecute = nameof(CanGoBack))]
    private Task PreviousPageAsync()
    {
        Page--;
        return RunAsync(LoadAsync);
    }

    [RelayCommand(CanExecute = nameof(CanGoForward))]
    private Task NextPageAsync()
    {
        Page++;
        return RunAsync(LoadAsync);
    }

    private bool CanGoBack() => Page > 1;

    private bool CanGoForward() => Page < TotalPages;

    [RelayCommand]
    private Task CreateUserAsync() => RunAsync(async () =>
    {
        var email = NewEmail.Trim();
        var roles = Selected(NewRoles);
        if (!ValidateNewUser(email, roles))
        {
            return;
        }

        var created = await _api.PostAsync<UserResponse>("users", new CreateUserRequest(email, NewPassword, roles));

        NewEmail = string.Empty;
        NewPassword = string.Empty;
        PasswordReset?.Invoke(this, EventArgs.Empty);
        foreach (var role in NewRoles)
        {
            role.IsSelected = false;
        }

        await LoadAsync();
        Show($"Account {created.Email} created.");
    });

    [RelayCommand]
    private Task SaveRolesAsync() => RunAsync(async () =>
    {
        if (SelectedUser is not { } selected)
        {
            return;
        }

        var roles = Selected(EditRoles);
        SetErrors(nameof(EditRoles), roles.Count == 0 ? ["Choose at least one role."] : []);
        if (roles.Count == 0)
        {
            return;
        }

        await _api.PutAsync<UserResponse>($"users/{selected.UserId}/roles", new UpdateUserRolesRequest(roles));
        await LoadAsync();
        Show($"Roles of {selected.Email} saved.");
    });

    [RelayCommand]
    private Task ToggleLockAsync() => RunAsync(async () =>
    {
        if (SelectedUser is not { } selected || !CanChangeLock)
        {
            return;
        }

        var locking = !selected.IsLocked;
        if (locking && !_confirm($"Lock {selected.Email}? This person will not be able to sign in."))
        {
            return;
        }

        await _api.PatchAsync<UserResponse>($"users/{selected.UserId}/lock", new LockUserRequest(locking));
        await LoadAsync();
        Show($"{selected.Email} is {(locking ? "locked" : "unlocked")}.");
    });

    private async Task LoadAsync()
    {
        var number = ++_loadNumber;
        var query = $"users?page={Page}&pageSize={PageSize}&sortBy={SortBy}&sortDir={(SortDescending ? "desc" : "asc")}";
        if (!string.IsNullOrWhiteSpace(Search))
        {
            query += $"&search={Uri.EscapeDataString(Search.Trim())}";
        }

        if (RoleFilter.Value is { } role)
        {
            query += $"&role={role}";
        }

        if (StatusFilter.Value is { } locked)
        {
            query += $"&isLocked={locked}";
        }

        var result = await _api.GetAsync<PagedResult<UserResponse>>(query);
        if (number != _loadNumber)
        {
            return; // a newer request is on its way
        }

        var selectedId = SelectedUser?.UserId;
        Users = result.Items;
        TotalCount = result.TotalCount;
        TotalPages = result.TotalPages;
        SelectedUser = Users.FirstOrDefault(u => u.UserId == selectedId);
    }

    /// <summary>Same checks as CreateUserRequestValidator on the server.</summary>
    private bool ValidateNewUser(string email, IReadOnlyList<string> roles)
    {
        SetErrors(nameof(NewEmail), email switch
        {
            "" => ["Enter an email."],
            { Length: > 256 } => ["The email is too long."],
            _ when !new EmailAddressAttribute().IsValid(email) => ["Enter a valid email address."],
            _ => [],
        });
        SetErrors(nameof(NewPassword), NewPassword switch
        {
            { Length: < 8 } => ["The password needs at least 8 characters."],
            { Length: > 128 } => ["The password is too long."],
            _ when !NewPassword.Any(char.IsAsciiLetterUpper) || !NewPassword.Any(char.IsAsciiLetterLower)
                   || !NewPassword.Any(char.IsAsciiDigit) => ["Use upper case, lower case and a digit."],
            _ => [],
        });
        SetErrors(nameof(NewRoles), roles.Count == 0 ? ["Choose at least one role."] : []);
        return !GetErrors(nameof(NewEmail)).Cast<string>().Any()
               && !GetErrors(nameof(NewPassword)).Cast<string>().Any()
               && !GetErrors(nameof(NewRoles)).Cast<string>().Any();
    }

    private async Task RunAsync(Func<Task> work)
    {
        Message = null;
        try
        {
            await work();
        }
        catch (ApiException ex)
        {
            // Field errors of the create form go next to their field; everything else is shown as a message.
            var onForm = false;
            foreach (var (field, property) in new[]
                     {
                         ("email", nameof(NewEmail)), ("password", nameof(NewPassword)), ("roles", nameof(NewRoles)),
                     })
            {
                if (ex.FieldErrors.TryGetValue(field, out var messages))
                {
                    SetErrors(property, messages);
                    onForm = true;
                }
            }

            if (!onForm)
            {
                Show(ex.Message, isError: true);
            }
        }
    }

    private void Show(string message, bool isError = false) => (Message, IsError) = (message, isError);

    private static IReadOnlyList<string> Selected(IEnumerable<RoleChoice> choices) =>
        choices.Where(c => c.IsSelected).Select(c => c.Name).ToList();
}
