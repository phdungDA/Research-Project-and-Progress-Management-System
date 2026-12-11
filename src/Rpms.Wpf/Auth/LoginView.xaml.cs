using System.ComponentModel;
using System.Windows;
using System.Windows.Controls;

namespace Rpms.Wpf.Auth;

/// <summary>View code only: moves the PasswordBox value and its errors between the control and the ViewModel.</summary>
public partial class LoginView : UserControl
{
    public LoginView()
    {
        InitializeComponent();
        DataContextChanged += OnDataContextChanged;
        Loaded += (_, _) => EmailBox.Focus();
    }

    private void OnDataContextChanged(object sender, DependencyPropertyChangedEventArgs e)
    {
        if (e.OldValue is LoginViewModel previous)
        {
            previous.ErrorsChanged -= OnErrorsChanged;
        }

        if (e.NewValue is LoginViewModel current)
        {
            current.ErrorsChanged += OnErrorsChanged;
        }

        PasswordInput.Clear();
        PasswordError.Text = string.Empty;
    }

    private void OnErrorsChanged(object? sender, DataErrorsChangedEventArgs e)
    {
        if (sender is LoginViewModel viewModel && e.PropertyName == nameof(LoginViewModel.Password))
        {
            PasswordError.Text = string.Join(" ", viewModel.GetErrors(e.PropertyName).Cast<string>());
        }
    }

    private void OnPasswordChanged(object sender, RoutedEventArgs e)
    {
        if (DataContext is LoginViewModel viewModel)
        {
            viewModel.Password = PasswordInput.Password;
        }
    }
}
