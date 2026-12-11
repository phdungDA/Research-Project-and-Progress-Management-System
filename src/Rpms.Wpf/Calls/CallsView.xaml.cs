using System.ComponentModel;
using System.Windows;
using System.Windows.Controls;

namespace Rpms.Wpf.Calls;

/// <summary>View code only: first load and server-side sorting.</summary>
public partial class CallsView : UserControl
{
    public CallsView()
    {
        InitializeComponent();
        DataContextChanged += OnDataContextChanged;
        Loaded += (_, _) => (DataContext as CallsViewModel)?.RefreshCommand.Execute(null);
    }

    private void OnDataContextChanged(object sender, DependencyPropertyChangedEventArgs e)
    {
        if (e.OldValue is CallsViewModel previous)
        {
            previous.PropertyChanged -= OnViewModelPropertyChanged;
        }

        if (e.NewValue is CallsViewModel current)
        {
            current.PropertyChanged += OnViewModelPropertyChanged;
            if (IsLoaded)
            {
                current.RefreshCommand.Execute(null);
            }
        }
    }

    private async void OnSorting(object sender, DataGridSortingEventArgs e)
    {
        e.Handled = true; // the server sorts all pages, not just the rows on screen
        if (DataContext is CallsViewModel viewModel)
        {
            var column = e.Column.SortMemberPath;
            await viewModel.SortAsync(column, viewModel.SortBy == column && !viewModel.SortDescending);
        }
    }

    // A DataGrid drops its sort arrows when the rows are replaced, so they are drawn again from the ViewModel.
    private void OnViewModelPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(CallsViewModel.Calls))
        {
            Dispatcher.BeginInvoke(ShowSortArrow);
        }
    }

    private void ShowSortArrow()
    {
        if (DataContext is not CallsViewModel viewModel)
        {
            return;
        }

        foreach (var column in CallGrid.Columns)
        {
            column.SortDirection = column.SortMemberPath != viewModel.SortBy ? null
                : viewModel.SortDescending ? ListSortDirection.Descending : ListSortDirection.Ascending;
        }
    }
}
