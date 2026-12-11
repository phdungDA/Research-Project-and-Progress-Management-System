using System.ComponentModel;
using System.Windows;
using System.Windows.Controls;

namespace Rpms.Wpf.Reviews;

/// <summary>View code shared by the lists of SCR-04 and SCR-05: first load and server-side sorting.</summary>
public static class ViewBehavior
{
    public static void LoadWhenShown(FrameworkElement view)
    {
        view.Loaded += (_, _) => (view.DataContext as IServerList)?.RefreshCommand.Execute(null);
        view.DataContextChanged += (_, e) =>
        {
            if (view.IsLoaded && e.NewValue is IServerList list)
            {
                list.RefreshCommand.Execute(null);
            }
        };
    }

    public static async Task SortOnServerAsync(object grid, DataGridSortingEventArgs e)
    {
        e.Handled = true; // the server sorts all pages, not just the rows on screen
        if (grid is not DataGrid { DataContext: IServerList list } table)
        {
            return;
        }

        var column = e.Column.SortMemberPath;
        await list.SortAsync(column, list.SortBy == column && !list.SortDescending);

        // The DataGrid drops its arrows when the rows are replaced, so the arrow is drawn again.
        foreach (var other in table.Columns)
        {
            other.SortDirection = other.SortMemberPath != list.SortBy ? null
                : list.SortDescending ? ListSortDirection.Descending : ListSortDirection.Ascending;
        }
    }
}
