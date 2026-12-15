using System.Windows;
using System.Windows.Controls;
using Rpms.Wpf.Reviews;

namespace Rpms.Wpf.Execution;

/// <summary>View code only: loads the project list when shown and sorts the expense list on the server.</summary>
public partial class BudgetExpensesView : UserControl
{
    public BudgetExpensesView()
    {
        InitializeComponent();
        Loaded += (_, _) => Refresh();
        DataContextChanged += (_, _) =>
        {
            if (IsLoaded)
            {
                Refresh();
            }
        };
    }

    private void Refresh() => (DataContext as BudgetExpensesViewModel)?.RefreshCommand.Execute(null);

    private async void OnSorting(object sender, DataGridSortingEventArgs e) =>
        await ViewBehavior.SortOnServerAsync(sender, e);
}
