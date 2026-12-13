using System.Net.Http;
using Rpms.Contracts.Common;
using Rpms.Contracts.Deliverables;
using Rpms.Contracts.Expenses;
using Rpms.Contracts.History;
using Rpms.Contracts.Milestones;
using Rpms.Contracts.Projects;
using Rpms.Wpf.Execution;

namespace Rpms.Wpf.Tests;

/// <summary>
/// SCR-06: the Research Office closes or cancels a project; SCR-06/07 show the status history of the project,
/// the selected deliverable and the selected expense (SRS 2.2, 6.1).
/// </summary>
public sealed class ProjectLifecycleAndHistoryTests
{
    private static ProjectDetailResponse Detail(string status, string? reason = null) => new(
        new ProjectSummaryResponse(1, "PRJ-1", 1, "Title", 1, "C1", 1, "O1", "PI", "AI", status,
            new DateOnly(2026, 1, 1), new DateOnly(2026, 12, 31), 1_000m),
        12, 1_200m, reason, []);

    private static PagedResult<T> Page<T>(params T[] items) => PagedResult<T>.Create(items, 1, 20, items.Length);

    private static PagedResult<HistoryEntryResponse> History(string to) =>
        Page(new HistoryEntryResponse(9, "ACTIVE", to, 3, "Research Office", DateTime.UtcNow, null));

    /// <summary>A project whose status moves to <paramref name="after"/> once it is closed or cancelled.</summary>
    private sealed class ProjectApi
    {
        public ProjectApi(string status, string after)
        {
            Status = status;
            Api = new FakeApi((r, _) =>
            {
                var path = r.RequestUri!.AbsolutePath;
                if (r.Method == HttpMethod.Patch)
                {
                    Status = after;
                    return FakeApi.Ok(Detail(Status));
                }

                return path.EndsWith("/projects/1") ? FakeApi.Ok(Detail(Status))
                    : path.EndsWith("/history") ? FakeApi.Ok(History(Status))
                    : FakeApi.Ok(Page<MilestoneResponse>());
            });
        }

        public string Status { get; private set; }

        public FakeApi Api { get; }
    }

    [Fact]
    public async Task The_workspace_shows_the_history_of_the_project()
    {
        var api = new ProjectApi("ACTIVE", "ACTIVE");
        var vm = new ProjectWorkspaceViewModel(api.Api.Client, 1, FakeApi.Pi, _ => true);

        await vm.LoadDetailAsync();

        Assert.Contains("GET history?entityType=PROJECT&entityId=1&pageSize=100&sortDir=desc", api.Api.Calls);
        Assert.Equal("ACTIVE → ACTIVE", Assert.Single(vm.History).Change);
        Assert.False(vm.IsError);
    }

    [Theory]
    [InlineData("ROLE_RO", "EVALUATED", true, false)]
    [InlineData("ROLE_RO", "ACTIVE", false, true)]
    [InlineData("ROLE_RO", "CLOSED", false, false)]
    [InlineData("ROLE_RO", "CANCELLED", false, false)]
    [InlineData("ROLE_PI", "EVALUATED", false, false)]
    [InlineData("ROLE_PI", "ACTIVE", false, false)]
    public async Task Only_the_research_office_closes_an_evaluated_project_or_cancels_an_active_one(
        string role, string status, bool close, bool cancel)
    {
        var api = new ProjectApi(status, status);
        var vm = new ProjectWorkspaceViewModel(api.Api.Client, 1, ExecutionRoles.From(FakeApi.User(role)), _ => true);

        await vm.LoadDetailAsync();

        Assert.Equal(close, vm.CanClose);
        Assert.Equal(cancel, vm.CanCancel);
        Assert.Equal(close || cancel, vm.HasLifecycleActions);
    }

    [Fact]
    public async Task Closing_asks_first_then_reloads_the_project_and_the_list()
    {
        var api = new ProjectApi("EVALUATED", "CLOSED");
        var answer = false;
        var listReloads = 0;
        var vm = new ProjectWorkspaceViewModel(api.Api.Client, 1, FakeApi.Office, _ => answer, null,
            () => { listReloads++; return Task.CompletedTask; });
        await vm.LoadDetailAsync();

        await vm.CloseProjectCommand.ExecuteAsync(null);
        Assert.DoesNotContain(api.Api.Calls, c => c.StartsWith("PATCH"));

        answer = true;
        await vm.CloseProjectCommand.ExecuteAsync(null);

        Assert.Contains("PATCH projects/1/close", api.Api.Calls);
        Assert.Equal("CLOSED", vm.Project!.Project.Status);
        Assert.False(vm.CanClose);
        Assert.Equal("ACTIVE → CLOSED", Assert.Single(vm.History).Change);
        Assert.Equal(1, listReloads);
        Assert.False(vm.IsError);
    }

    [Fact]
    public async Task Cancelling_needs_a_reason_and_sends_it()
    {
        var api = new ProjectApi("ACTIVE", "CANCELLED");
        var listReloads = 0;
        var vm = new ProjectWorkspaceViewModel(api.Api.Client, 1, FakeApi.Office, _ => true, null,
            () => { listReloads++; return Task.CompletedTask; });
        await vm.LoadDetailAsync();

        await vm.CancelProjectCommand.ExecuteAsync(null);
        Assert.NotEmpty(vm.GetErrors(nameof(vm.CancelReason)).Cast<string>());
        Assert.DoesNotContain(api.Api.Calls, c => c.StartsWith("PATCH"));

        vm.CancelReason = "  Funding withdrawn  ";
        await vm.CancelProjectCommand.ExecuteAsync(null);

        var patch = api.Api.Requests.Single(r => r.Call.StartsWith("PATCH"));
        Assert.Equal("PATCH projects/1/cancel", patch.Call);
        Assert.Contains("\"reason\":\"Funding withdrawn\"", patch.Body);
        Assert.Equal("CANCELLED", vm.Project!.Project.Status);
        Assert.Equal(string.Empty, vm.CancelReason);
        Assert.False(vm.CanCancel);
        Assert.Equal(1, listReloads);
    }

    [Fact]
    public async Task Selecting_a_deliverable_loads_its_history()
    {
        var deliverable = new DeliverableResponse(4, 1, null, null, "Report", "REPORT", false, "r.pdf", "SUBMITTED",
            null, 1, "U", DateTime.UtcNow, null, null);
        var api = new FakeApi((r, _) => r.RequestUri!.AbsolutePath.EndsWith("/history") ? FakeApi.Ok(History("SUBMITTED"))
            : r.RequestUri.AbsolutePath.EndsWith("/deliverables") ? FakeApi.Ok(Page(deliverable))
            : FakeApi.Ok(Page<MilestoneResponse>()));
        var vm = new DeliverablesViewModel(api.Client, 1, FakeApi.Office, true, _ => { });
        await vm.LoadAsync();

        await vm.SelectedHistory.LoadAsync(vm.Items[0].DeliverableId);

        Assert.Contains("GET history?entityType=DELIVERABLE&entityId=4&pageSize=100&sortDir=desc", api.Calls);
        Assert.Equal("ACTIVE → SUBMITTED", Assert.Single(vm.SelectedHistory.History).Change);
    }

    [Fact]
    public async Task Selecting_an_expense_loads_its_history_and_an_error_stays_in_the_history()
    {
        var expense = new ExpenseResponse(3, 1, 2, "TRAVEL", "Bus", 10m, new DateOnly(2026, 1, 2), null, "PENDING_RO",
            1, "U", null, null, null, null);
        var failHistory = false;
        var api = new FakeApi((r, _) => !r.RequestUri!.AbsolutePath.EndsWith("/history") ? FakeApi.Ok(Page(expense))
            : failHistory ? FakeApi.Problem(System.Net.HttpStatusCode.Forbidden, "ERR_FORBIDDEN_RESOURCE", "Not yours.")
            : FakeApi.Ok(History("PENDING_RO")));
        var vm = new ExpensesViewModel(api.Client, 1, FakeApi.Office, true, _ => true);
        await vm.LoadAsync();

        await vm.SelectedHistory.LoadAsync(vm.List.Items[0].ExpenseId);
        Assert.Contains("GET history?entityType=EXPENSE&entityId=3&pageSize=100&sortDir=desc", api.Calls);
        Assert.Single(vm.SelectedHistory.History);

        failHistory = true;
        await vm.SelectedHistory.LoadAsync(3);
        Assert.Empty(vm.SelectedHistory.History);
        Assert.NotNull(vm.SelectedHistory.Error);
        Assert.False(vm.IsError);

        await vm.SelectedHistory.LoadAsync(null);
        Assert.Null(vm.SelectedHistory.Error);
    }

    [Fact]
    public async Task Choosing_a_row_starts_the_history_load()
    {
        var expense = new ExpenseResponse(3, 1, 2, "TRAVEL", "Bus", 10m, new DateOnly(2026, 1, 2), null, "PENDING_RO",
            1, "U", null, null, null, null);
        var api = new FakeApi((r, _) => r.RequestUri!.AbsolutePath.EndsWith("/history")
            ? FakeApi.Ok(History("PENDING_RO")) : FakeApi.Ok(Page(expense)));
        var vm = new ExpensesViewModel(api.Client, 1, FakeApi.Office, true, _ => true);
        await vm.LoadAsync();

        vm.List.Selected = vm.List.Items[0];

        await WaitForAsync(() => vm.SelectedHistory.History.Count == 1);
        Assert.Contains(api.Calls, c => c.StartsWith("GET history?entityType=EXPENSE&entityId=3"));
    }

    private static async Task WaitForAsync(Func<bool> done)
    {
        for (var i = 0; i < 100 && !done(); i++)
        {
            await Task.Delay(20);
        }

        Assert.True(done());
    }
}
