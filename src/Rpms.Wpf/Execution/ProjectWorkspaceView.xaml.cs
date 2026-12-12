using System.Windows;
using System.Windows.Controls;
using Microsoft.Win32;

namespace Rpms.Wpf.Execution;

/// <summary>View code only: the file dialog of the deliverable upload.</summary>
public partial class ProjectWorkspaceView : UserControl
{
    public ProjectWorkspaceView() => InitializeComponent();

    private void OnBrowse(object sender, RoutedEventArgs e)
    {
        if (DataContext is not ProjectWorkspaceViewModel { Deliverables: { } deliverables })
        {
            return;
        }

        var dialog = new OpenFileDialog { Filter = "Deliverables (*.pdf;*.docx;*.zip;*.csv)|*.pdf;*.docx;*.zip;*.csv" };
        if (dialog.ShowDialog() == true)
        {
            deliverables.FilePath = dialog.FileName;
        }
    }
}
