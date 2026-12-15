using System.ComponentModel;
using System.Windows;
using System.Windows.Controls;
using Rpms.Contracts.Reports;

namespace Rpms.Wpf.Dashboard;

/// <summary>View code only: first load, the draft column and the click on a table cell.</summary>
public partial class DashboardView : UserControl
{
    public DashboardView()
    {
        InitializeComponent();
        Loaded += (_, _) => Refresh();
        DataContextChanged += OnDataContextChanged;
    }

    private DashboardViewModel? ViewModel => DataContext as DashboardViewModel;

    private void Refresh() => ViewModel?.RefreshCommand.Execute(null);

    private void OnDataContextChanged(object sender, DependencyPropertyChangedEventArgs e)
    {
        if (e.OldValue is DashboardViewModel previous)
        {
            previous.PropertyChanged -= OnViewModelPropertyChanged;
        }

        if (e.NewValue is DashboardViewModel current)
        {
            current.PropertyChanged += OnViewModelPropertyChanged;
            if (IsLoaded)
            {
                Refresh();
            }
        }
    }

    private void OnViewModelPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(DashboardViewModel.HasDraftCancelled))
        {
            DraftColumn.Visibility = ViewModel?.HasDraftCancelled == true ? Visibility.Visible : Visibility.Collapsed;
        }
    }

    private async void OnCellSelected(object sender, SelectedCellsChangedEventArgs e)
    {
        if (e.AddedCells.Count == 0 || ViewModel is not { } viewModel)
        {
            return;
        }

        var cell = e.AddedCells[0];
        if (cell.Item is OrganisationReportRow row && cell.Column.Header is string column)
        {
            await viewModel.DrillTableCellAsync(row, column);
        }
    }
}
