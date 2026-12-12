using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;
using Rpms.Contracts.Budgets;
using Rpms.Contracts.Common;
using Rpms.Contracts.Expenses;
using Rpms.Contracts.Milestones;
using Rpms.Contracts.Projects;
using Rpms.Wpf.Dashboard;
using Rpms.Wpf.Execution;
using Rpms.Wpf.Shell;

namespace Rpms.Wpf.Tests;

/// <summary>Opens SCR-06 and SCR-07 for real (XAML, data templates, bindings) to prove they do not crash.</summary>
public sealed class ExecutionViewsSmokeTests
{
    private static readonly ProjectSummaryResponse Project = new(1, "PRJ-1", 1, "Title", 1, "C1", 1, "O1", "PI", "AI", "ACTIVE",
        new DateOnly(2026, 1, 1), new DateOnly(2026, 12, 31), 1_000m);

    private static FakeApi Api() => new((r, _) =>
    {
        var path = r.RequestUri!.AbsolutePath;
        return path.EndsWith("/projects/1") ? FakeApi.Ok(new ProjectDetailResponse(Project, 12, 1_200m, null, []))
            : path.EndsWith("/projects") ? FakeApi.Ok(PagedResult<ProjectSummaryResponse>.Create([Project], 1, 20, 1))
            : path.Contains("budgets") ? FakeApi.Ok(new ProjectBudgetResponse(1, 1_000m, 600m, 100m,
                [new BudgetLineResponse(1, "PERSONNEL", 600m, 100m, 500m)]))
            : path.Contains("expenses") ? FakeApi.Ok(PagedResult<ExpenseResponse>.Create(
                [new ExpenseResponse(3, 1, 1, "PERSONNEL", "Bus", 10m, new DateOnly(2026, 1, 2), null, "PENDING_RO", 1, "U", null, null, null, null)], 1, 20, 1))
            : path.Contains("milestones") ? FakeApi.Ok(PagedResult<MilestoneResponse>.Create(
                [new MilestoneResponse(5, 1, "M1", "Design", new DateOnly(2020, 6, 1), 0, "PLANNED", null, true)], 1, 20, 1))
            : FakeApi.Ok(PagedResult<MilestoneResponse>.Create([], 1, 20, 0));
    });

    private static void OnSta(Action test)
    {
        Exception? failure = null;
        var thread = new Thread(() =>
        {
            try
            {
                test();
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
            throw new Exception("The view failed.", failure);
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

    [Fact]
    public void SCR_06_opens_and_shows_the_project_milestones_and_deliverables()
    {
        OnSta(() =>
        {
            EnsureApp();
            var screen = ScreenCatalog.All.Single(s => s.Id == "SCR-06").CreateViewModel(Api().Client, FakeApi.User("ROLE_PI"));
            var window = new Window { Content = new ContentControl { Content = screen }, Width = 1100, Height = 700 };
            window.Show();
            var list = (ProjectsViewModel)screen;
            Pump(window, () => list.Items.Count == 1);
            list.Selected = list.Items[0];
            Pump(window, () => list.Detail is ProjectWorkspaceViewModel { Milestones.Items.Count: 1 });
            window.UpdateLayout();

            Assert.IsType<ProjectWorkspaceViewModel>(list.Detail);
            window.Close();
        });
    }

    [Fact]
    public void SCR_07_opens_and_shows_the_budget_and_expenses_of_a_project()
    {
        OnSta(() =>
        {
            EnsureApp();
            var screen = ScreenCatalog.All.Single(s => s.Id == "SCR-07").CreateViewModel(Api().Client, FakeApi.User("ROLE_RO"));
            var window = new Window { Content = new ContentControl { Content = screen }, Width = 1100, Height = 700 };
            window.Show();
            var vm = (BudgetExpensesViewModel)screen;
            Pump(window, () => vm.Projects.Count == 1);
            vm.SelectedProject = vm.Projects[0];
            Pump(window, () => vm.Expenses?.List.Items.Count == 1);
            window.UpdateLayout();

            Assert.Single(vm.Expenses!.List.Items);
            Assert.NotNull(vm.Budget);
            window.Close();
        });
    }

    [Fact]
    public void SCR_08_opens_and_draws_the_cards_the_table_and_the_four_charts()
    {
        OnSta(() =>
        {
            EnsureApp();
            var screen = ScreenCatalog.All.Single(s => s.Id == "SCR-08").CreateViewModel(DashboardTests.Api().Client, FakeApi.User("ROLE_RO"));
            var window = new Window { Content = new ContentControl { Content = screen }, Width = 1200, Height = 900 };
            window.Show();
            var vm = (DashboardViewModel)screen;
            Pump(window, () => vm.Rows.Count == 2);
            window.UpdateLayout();

            Assert.Equal(2, vm.Rows.Count);
            Assert.Equal(3, vm.StackedSeries.Length);
            Assert.Equal(3, vm.DonutSeries.Length);
            Assert.Equal(2, vm.ColumnSeries.Length);
            Assert.Single(vm.LineSeries);
            window.Close();
        });
    }
}
