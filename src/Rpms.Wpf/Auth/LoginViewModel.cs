using System.ComponentModel.DataAnnotations;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Rpms.Contracts.Auth;
using Rpms.Wpf.Api;
using Rpms.Wpf.Common;

namespace Rpms.Wpf.Auth;

/// <summary>Sign-in part of SCR-01: POST /auth/login and GET /auth/me.</summary>
public partial class LoginViewModel : ValidatableViewModel
{
    private readonly ApiClient _api;
    private readonly Action<CurrentUserResponse> _signedIn;

    [ObservableProperty]
    private string _email = string.Empty;

    [ObservableProperty]
    private string? _message;

    public LoginViewModel(ApiClient api, Action<CurrentUserResponse> signedIn, string? message = null)
    {
        _api = api;
        _signedIn = signedIn;
        _message = message;
    }

    /// <summary>Set by the view, because PasswordBox.Password cannot be bound.</summary>
    public string Password { get; set; } = string.Empty;

    partial void OnEmailChanged(string value) => SetErrors(nameof(Email));

    [RelayCommand]
    private async Task SignInAsync()
    {
        Message = null;
        if (!Validate())
        {
            return;
        }

        try
        {
            _signedIn(await _api.SignInAsync(Email.Trim(), Password));
        }
        catch (ApiException ex)
        {
            SetErrors(nameof(Email), ex.FieldErrors.GetValueOrDefault("email") ?? []);
            SetErrors(nameof(Password), ex.FieldErrors.GetValueOrDefault("password") ?? []);
            Message = HasErrors ? null : ex.Message;
        }
    }

    /// <summary>Same format checks as LoginRequestValidator on the server.</summary>
    private bool Validate()
    {
        var email = Email.Trim();
        SetErrors(nameof(Email), email switch
        {
            "" => ["Enter your email."],
            { Length: > 256 } => ["The email is too long."],
            _ when !new EmailAddressAttribute().IsValid(email) => ["Enter a valid email address."],
            _ => [],
        });
        SetErrors(nameof(Password), Password switch
        {
            "" => ["Enter your password."],
            { Length: > 128 } => ["The password is too long."],
            _ => [],
        });
        return !HasErrors;
    }
}
