using System.Windows.Controls;
using Rpms.Wpf.Reviews;

namespace Rpms.Wpf.Execution;

/// <summary>View code only: first load and server-side sorting.</summary>
public partial class ProjectsView : UserControl
{
    public ProjectsView()
    {
        InitializeComponent();
        ViewBehavior.LoadWhenShown(this);
    }

    private async void OnSorting(object sender, DataGridSortingEventArgs e) =>
        await ViewBehavior.SortOnServerAsync(sender, e);
}
