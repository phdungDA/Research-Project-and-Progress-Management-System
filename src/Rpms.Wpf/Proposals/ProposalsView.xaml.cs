using System.ComponentModel;
using System.Windows;
using System.Windows.Controls;

namespace Rpms.Wpf.Proposals;

/// <summary>View code only: first load and server-side sorting.</summary>
public partial class ProposalsView : UserControl
{
    public ProposalsView()
    {
        InitializeComponent();
        DataContextChanged += OnDataContextChanged;
        Loaded += (_, _) => (DataContext as ProposalsViewModel)?.RefreshCommand.Execute(null);
    }

    private void OnDataContextChanged(object sender, DependencyPropertyChangedEventArgs e)
    {
        if (e.OldValue is ProposalsViewModel previous)
        {
            previous.PropertyChanged -= OnViewModelPropertyChanged;
        }

        if (e.NewValue is ProposalsViewModel current)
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
        if (DataContext is ProposalsViewModel viewModel)
        {
            var column = e.Column.SortMemberPath;
            await viewModel.SortAsync(column, viewModel.SortBy == column && !viewModel.SortDescending);
        }
    }

    // A DataGrid drops its sort arrows when the rows are replaced, so they are drawn again from the ViewModel.
    private void OnViewModelPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(ProposalsViewModel.Proposals))
        {
            Dispatcher.BeginInvoke(ShowSortArrow);
        }
    }

    private void ShowSortArrow()
    {
        if (DataContext is not ProposalsViewModel viewModel)
        {
            return;
        }

        foreach (var column in ProposalGrid.Columns)
        {
            column.SortDirection = column.SortMemberPath != viewModel.SortBy ? null
                : viewModel.SortDescending ? ListSortDirection.Descending : ListSortDirection.Ascending;
        }
    }
}
