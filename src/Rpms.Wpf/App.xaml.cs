using System.Net.Http;
using System.Windows;
using System.Windows.Threading;
using Rpms.Wpf.Api;
using Rpms.Wpf.Configuration;
using Rpms.Wpf.Shell;

namespace Rpms.Wpf;

/// <summary>Composition root: reads the settings, builds the ApiClient and opens the main window.</summary>
public partial class App : Application
{
    private HttpClient? _http;

    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);
        DispatcherUnhandledException += OnUnhandledException;

        AppSettings settings;
        try
        {
            settings = AppSettings.Load();
        }
        catch (InvalidOperationException ex)
        {
            MessageBox.Show(ex.Message, "RPMS", MessageBoxButton.OK, MessageBoxImage.Error);
            Shutdown(1);
            return;
        }

        _http = new HttpClient();
        var session = new SessionStore();
        var api = new ApiClient(_http, settings.ApiBaseUrl, session);
        new MainWindow { DataContext = new MainViewModel(api, session) }.Show();
    }

    protected override void OnExit(ExitEventArgs e)
    {
        _http?.Dispose();
        base.OnExit(e);
    }

    private static void OnUnhandledException(object sender, DispatcherUnhandledExceptionEventArgs e)
    {
        MessageBox.Show(e.Exception.Message, "RPMS", MessageBoxButton.OK, MessageBoxImage.Error);
        e.Handled = true;
    }
}
