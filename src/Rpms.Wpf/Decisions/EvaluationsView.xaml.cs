using System.Windows.Controls;
using Rpms.Wpf.Reviews;

namespace Rpms.Wpf.Decisions;

/// <summary>View code only: first load and server-side sorting.</summary>
public partial class EvaluationsView : UserControl
{
    public EvaluationsView()
    {
        InitializeComponent();
        ViewBehavior.LoadWhenShown(this);
    }

    private async void OnSorting(object sender, DataGridSortingEventArgs e) =>
        await ViewBehavior.SortOnServerAsync(sender, e);
}
