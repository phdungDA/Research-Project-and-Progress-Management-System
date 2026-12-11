using System.ComponentModel;
using System.Windows;
using System.Windows.Controls;

namespace Rpms.Wpf.Users;

/// <summary>View code only: server-side sorting, the PasswordBox and the errors that have no bound input.</summary>
public partial class UserAdminView : UserControl
{
    public UserAdminView()
    {
        InitializeComponent();
        DataContextChanged += OnDataContextChanged;
        Loaded += (_, _) => (DataContext as UserAdminViewModel)?.RefreshCommand.Execute(null);
    }

    private void OnDataContextChanged(object sender, DependencyPropertyChangedEventArgs e)
    {
        if (e.OldValue is UserAdminViewModel previous)
        {
            previous.ErrorsChanged -= OnErrorsChanged;
            previous.PasswordReset -= OnPasswordReset;
            previous.PropertyChanged -= OnViewModelPropertyChanged;
        }

        if (e.NewValue is UserAdminViewModel current)
        {
            current.ErrorsChanged += OnErrorsChanged;
            current.PasswordReset += OnPasswordReset;
            current.PropertyChanged += OnViewModelPropertyChanged;
            if (IsLoaded)
            {
                current.RefreshCommand.Execute(null); // WPF kept this view for another ViewModel, so Loaded will not fire
            }
        }
    }

    private async void OnSorting(object sender, DataGridSortingEventArgs e)
    {
        e.Handled = true; // the server sorts all pages, not just the rows on screen
        if (DataContext is not UserAdminViewModel viewModel)
        {
            return;
        }

        var column = e.Column.SortMemberPath;
        await viewModel.SortAsync(column, viewModel.SortBy == column && !viewModel.SortDescending);
    }

    // A DataGrid drops its sort arrows when the rows are replaced, so they are drawn again from the ViewModel.
    private void OnViewModelPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(UserAdminViewModel.Users))
        {
            Dispatcher.BeginInvoke(ShowSortArrow);
        }
    }

    private void ShowSortArrow()
    {
        if (DataContext is not UserAdminViewModel viewModel)
        {
            return;
        }

        foreach (var column in UserGrid.Columns)
        {
            column.SortDirection = column.SortMemberPath != viewModel.SortBy ? null
                : viewModel.SortDescending ? ListSortDirection.Descending : ListSortDirection.Ascending;
        }
    }

    private void OnErrorsChanged(object? sender, DataErrorsChangedEventArgs e)
    {
        if (sender is not UserAdminViewModel viewModel)
        {
            return;
        }

        var target = e.PropertyName switch
        {
            nameof(UserAdminViewModel.NewPassword) => NewPasswordError,
            nameof(UserAdminViewModel.NewRoles) => NewRolesError,
            nameof(UserAdminViewModel.EditRoles) => EditRolesError,
            _ => null,
        };
        if (target is not null)
        {
            target.Text = string.Join(" ", viewModel.GetErrors(e.PropertyName).Cast<string>());
        }
    }

    private void OnPasswordReset(object? sender, EventArgs e) => NewPasswordBox.Clear();

    private void OnPasswordChanged(object sender, RoutedEventArgs e)
    {
        if (DataContext is UserAdminViewModel viewModel)
        {
            viewModel.NewPassword = NewPasswordBox.Password;
        }
    }
}
