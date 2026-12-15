using System.Net;
using System.Net.Http;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;
using Rpms.Contracts.Calls;
using Rpms.Contracts.Common;
using Rpms.Contracts.History;
using Rpms.Wpf.Calls;

namespace Rpms.Wpf.Tests;

/// <summary>SCR-02 shows the status history of the selected call (SRS 6.1).</summary>
public sealed class CallEditorHistoryTests
{
    private const string HistoryCall = "GET history?entityType=CALL&entityId=7&pageSize=100&sortDir=desc";

    private static CallDetailResponse Call(string status) => new(7, "CALL-1", "Call", 2026,
        new DateOnly(2026, 1, 1), new DateOnly(2026, 2, 1), 1_000m, status, DateTime.UtcNow, 100m,
        [new CriterionResponse(1, "Quality", null, 100m, 10m)], []);

    private static PagedResult<HistoryEntryResponse> History(params HistoryEntryResponse[] items) =>
        PagedResult<HistoryEntryResponse>.Create(items, 1, 100, items.Length);

    private static CallEditorViewModel Editor(FakeApi api, string? status, bool isOffice = true) =>
        new(api.Client, isOffice, status is null ? null : Call(status), _ => true, _ => Task.CompletedTask);

    [Fact]
    public async Task The_history_of_the_call_is_loaded_newest_first()
    {
        var api = new FakeApi((_, _) => FakeApi.Ok(History(
            new HistoryEntryResponse(2, "DRAFT", "PUBLISHED", 3, "Research Office", DateTime.UtcNow, null),
            new HistoryEntryResponse(1, null, "DRAFT", 3, null, DateTime.UtcNow.AddDays(-1), "Created"))));
        var editor = Editor(api, "PUBLISHED");

        await editor.LoadHistoryAsync();

        Assert.Equal([HistoryCall], api.Calls);
        Assert.Equal(["DRAFT → PUBLISHED", "DRAFT"], editor.History.Select(h => h.Change));
        Assert.Equal(["Research Office", "Account 3"], editor.History.Select(h => h.ChangedBy));
        Assert.Equal("Created", editor.History[1].Note);
    }

    [Fact]
    public async Task A_new_call_has_no_history_to_load()
    {
        var api = new FakeApi((_, _) => throw new InvalidOperationException("No request expected."));
        var editor = Editor(api, null);

        await editor.LoadHistoryAsync();

        Assert.Empty(editor.History);
        Assert.Empty(api.Calls);
    }

    [Fact]
    public async Task Publishing_reloads_the_history()
    {
        var api = new FakeApi((request, _) => request.Method == HttpMethod.Patch
            ? FakeApi.Ok(Call("PUBLISHED"))
            : FakeApi.Ok(History(new HistoryEntryResponse(2, "DRAFT", "PUBLISHED", 3, "RO", DateTime.UtcNow, null))));
        var editor = Editor(api, "DRAFT");

        await editor.PublishCommand.ExecuteAsync(null);

        Assert.Equal(["PATCH calls/7/publish", HistoryCall], api.Calls);
        Assert.Equal("DRAFT → PUBLISHED", Assert.Single(editor.History).Change);
        Assert.False(editor.IsError);
    }

    [Fact]
    public async Task A_history_error_is_shown_on_the_screen()
    {
        var api = new FakeApi((_, _) => FakeApi.Problem(HttpStatusCode.Forbidden, "ERR_FORBIDDEN_RESOURCE", "Not yours."));
        var editor = Editor(api, "PUBLISHED", isOffice: false);

        await editor.LoadHistoryAsync();

        Assert.Empty(editor.History);
        Assert.True(editor.IsError);
        Assert.NotNull(editor.Message);
    }

    [Fact]
    public async Task The_history_tab_of_SCR_02_draws_the_rows()
    {
        var api = new FakeApi((_, _) => FakeApi.Ok(History(
            new HistoryEntryResponse(2, "DRAFT", "PUBLISHED", 3, "RO", DateTime.UtcNow, null))));
        var editor = Editor(api, "PUBLISHED");
        await editor.LoadHistoryAsync();

        // The view looks up the shared theme (PrimaryButton…) in the application resources, so the App must
        // exist even when this test runs before the view smoke tests of the other screens.
        Exception? failure = null;
        var thread = new Thread(() =>
        {
            try
            {
                EnsureApp();
                var view = new CallEditorView { DataContext = editor };
                var window = new Window { Content = view, Width = 1100, Height = 700 };
                window.Show();
                var tabs = FindChild<TabControl>(view)!;
                tabs.SelectedIndex = tabs.Items.Count - 1;
                Pump(window, () => FindChild<DataGrid>(tabs) is { Items.Count: 1 });

                Assert.Equal("History", ((TabItem)tabs.SelectedItem).Header);
                Assert.Single(FindChild<DataGrid>(tabs)!.Items);
                window.Close();
            }
            catch (Exception ex)
            {
                failure = ex;
            }
        });
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        thread.Join();
        if (failure is not null)
        {
            throw new Exception("The SCR-02 history tab failed.", failure);
        }
    }

    private static void EnsureApp()
    {
        if (Application.Current is null)
        {
            var app = new Rpms.Wpf.App { ShutdownMode = ShutdownMode.OnExplicitShutdown };
            app.InitializeComponent();
        }
    }

    private static void Pump(Window window, Func<bool> done)
    {
        var deadline = DateTime.UtcNow.AddSeconds(10);
        while (!done() && DateTime.UtcNow < deadline)
        {
            window.Dispatcher.Invoke(() => { }, DispatcherPriority.Background);
            Thread.Sleep(20);
        }
    }

    /// <summary>The first visible descendant of type T.</summary>
    private static T? FindChild<T>(DependencyObject parent) where T : FrameworkElement
    {
        for (var i = 0; i < VisualTreeHelper.GetChildrenCount(parent); i++)
        {
            var child = VisualTreeHelper.GetChild(parent, i);
            if (child is T { IsVisible: true } found)
            {
                return found;
            }

            if (FindChild<T>(child) is { } deeper)
            {
                return deeper;
            }
        }

        return null;
    }
}
