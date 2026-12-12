using System.ComponentModel;
using System.Net;
using System.Net.Http;
using Rpms.Contracts.Budgets;
using Rpms.Contracts.Common;
using Rpms.Contracts.Deliverables;
using Rpms.Contracts.Expenses;
using Rpms.Contracts.Milestones;
using Rpms.Contracts.Projects;
using Rpms.Wpf.Execution;

namespace Rpms.Wpf.Tests;

public sealed class ExecutionViewModelTests
{
    private static readonly ProjectSummaryResponse Project = new(1, "PRJ-1", 1, "Title", 1, "C1", 1, "O1", "PI", "AI", "ACTIVE",
        new DateOnly(2026, 1, 1), new DateOnly(2026, 12, 31), 1_000m);

    private static PagedResult<T> Page<T>(params T[] items) => PagedResult<T>.Create(items, 1, 20, items.Length);

    private static MilestoneResponse Milestone(int id, string status = "PLANNED", int pct = 0) =>
        new(id, 1, $"M{id}", "Design", new DateOnly(2026, 6, 1), pct, status, null, false);

    private static DeliverableResponse Deliverable(int id, string status) =>
        new(id, 1, null, null, "Report", "REPORT", false, "r.pdf", status, null, 1, "U", DateTime.UtcNow, null, null);

    private static ExpenseResponse Expense(int id, string status) =>
        new(id, 1, 2, "TRAVEL", "Bus", 10m, new DateOnly(2026, 1, 2), null, status, 1, "U", null, null, null, null);

    private static ProjectBudgetResponse Budget() => new(1, 1_000m, 600m, 100m,
    [
        new BudgetLineResponse(1, "PERSONNEL", 500m, 100m, 400m),
        new BudgetLineResponse(2, "TRAVEL", 100m, 0m, 100m),
    ]);

    private static string[] ErrorsOf(INotifyDataErrorInfo vm, string property) =>
        vm.GetErrors(property).Cast<string>().ToArray();

    // ---- Milestones ----

    [Fact]
    public async Task The_PI_of_an_active_project_can_plan_and_a_Researcher_only_update_progress()
    {
        var api = new FakeApi((_, _) => FakeApi.Ok(Page(Milestone(5))));
        var pi = new MilestonesViewModel(api.Client, 1, FakeApi.Pi, true, _ => true);
        var researcher = new MilestonesViewModel(api.Client, 1, FakeApi.Researcher, true, _ => true);
        var closed = new MilestonesViewModel(api.Client, 1, FakeApi.Pi, false, _ => true);
        await Task.WhenAll(pi.LoadAsync(), researcher.LoadAsync(), closed.LoadAsync());
        pi.Selected = pi.Items[0];
        researcher.Selected = researcher.Items[0];
        closed.Selected = closed.Items[0];

        Assert.True(pi.CanPlan);
        Assert.True(pi.CanUpdateProgress);
        Assert.True(pi.CanDelete);
        Assert.False(researcher.CanPlan);
        Assert.True(researcher.CanUpdateProgress);
        Assert.False(closed.CanPlan);
        Assert.False(closed.CanUpdateProgress);
    }

    [Fact]
    public async Task Saving_an_invalid_milestone_shows_errors_and_calls_nothing()
    {
        var api = new FakeApi((_, _) => FakeApi.Ok(Page<MilestoneResponse>()));
        var vm = new MilestonesViewModel(api.Client, 1, FakeApi.Pi, true, _ => true);
        await vm.LoadAsync();
        api.Requests.Clear();

        vm.Code = "m 1";
        await vm.SaveCommand.ExecuteAsync(null);

        Assert.NotEmpty(ErrorsOf(vm, nameof(vm.Code)));
        Assert.NotEmpty(ErrorsOf(vm, nameof(vm.Title)));
        Assert.NotEmpty(ErrorsOf(vm, nameof(vm.DueDate)));
        Assert.True(vm.HasErrors);
        Assert.Empty(api.Requests);
    }

    [Fact]
    public async Task A_new_milestone_is_created_and_the_list_reloaded()
    {
        var created = Milestone(7);
        var api = new FakeApi((r, _) => r.Method == HttpMethod.Post ? FakeApi.Ok(created, HttpStatusCode.Created) : FakeApi.Ok(Page(created)));
        var vm = new MilestonesViewModel(api.Client, 1, FakeApi.Pi, true, _ => true);
        await vm.LoadAsync();

        (vm.Code, vm.Title, vm.DueDate) = ("M7", "Design", new DateTime(2026, 6, 1));
        await vm.SaveCommand.ExecuteAsync(null);

        Assert.Contains("POST projects/1/milestones", api.Calls);
        Assert.Contains("\"code\":\"M7\"", api.Requests.First(r => r.Call.StartsWith("POST")).Body);
        Assert.Equal(7, vm.Selected?.MilestoneId);
        Assert.False(vm.IsError);
    }

    [Fact]
    public async Task The_due_date_of_a_completed_milestone_is_locked_and_API_field_errors_show_on_the_form()
    {
        var api = new FakeApi((r, _) => r.Method == HttpMethod.Put
            ? FakeApi.Problem(HttpStatusCode.UnprocessableEntity, "ERR_X", "Title is taken.", new Dictionary<string, string[]> { ["title"] = ["Title is taken."] })
            : FakeApi.Ok(Page(Milestone(5, "COMPLETED", 100))));
        var vm = new MilestonesViewModel(api.Client, 1, FakeApi.Pi, true, _ => true);
        await vm.LoadAsync();
        vm.Selected = vm.Items[0];

        Assert.True(vm.IsDueDateLocked);
        Assert.False(vm.IsDueDateEditable);

        await vm.SaveCommand.ExecuteAsync(null);

        Assert.True(vm.IsError);
        Assert.Equal(["Title is taken."], ErrorsOf(vm, nameof(vm.Title)));
    }

    [Fact]
    public async Task Progress_must_be_a_whole_number_from_0_to_100_and_delete_asks_first()
    {
        var api = new FakeApi((r, _) => r.Method == HttpMethod.Delete ? new HttpResponseMessage(HttpStatusCode.NoContent)
            : r.Method == HttpMethod.Patch ? FakeApi.Ok(Milestone(5, "IN_PROGRESS", 40)) : FakeApi.Ok(Page(Milestone(5))));
        var asked = new List<string>();
        var vm = new MilestonesViewModel(api.Client, 1, FakeApi.Pi, true, q => { asked.Add(q); return false; });
        await vm.LoadAsync();
        vm.Selected = vm.Items[0];

        vm.ProgressText = "150";
        await vm.UpdateProgressCommand.ExecuteAsync(null);
        Assert.DoesNotContain(api.Calls, c => c.StartsWith("PATCH"));

        vm.ProgressText = "40";
        await vm.UpdateProgressCommand.ExecuteAsync(null);
        Assert.Contains("PATCH milestones/5/progress", api.Calls);

        await vm.DeleteCommand.ExecuteAsync(null);
        Assert.Single(asked);
        Assert.DoesNotContain(api.Calls, c => c.StartsWith("DELETE"));
    }

    // ---- Deliverables ----

    [Fact]
    public void File_checks_cover_size_and_format()
    {
        var pdf = Path.Combine(Path.GetTempPath(), $"{Guid.NewGuid():N}.pdf");
        var exe = Path.Combine(Path.GetTempPath(), $"{Guid.NewGuid():N}.exe");
        var big = Path.Combine(Path.GetTempPath(), $"{Guid.NewGuid():N}.zip");
        File.WriteAllText(pdf, "x");
        File.WriteAllText(exe, "x");
        using (var stream = File.Create(big))
        {
            stream.SetLength(DeliverablesViewModel.MaxFileBytes + 1);
        }

        try
        {
            Assert.Null(DeliverablesViewModel.FileError(pdf));
            Assert.Contains("PDF, DOCX, ZIP and CSV", DeliverablesViewModel.FileError(exe));
            Assert.Contains("20 MB", DeliverablesViewModel.FileError(big));
            Assert.Contains("not found", DeliverablesViewModel.FileError(pdf + ".pdf"));
            Assert.NotNull(DeliverablesViewModel.FileError(""));
        }
        finally
        {
            File.Delete(pdf);
            File.Delete(exe);
            File.Delete(big);
        }
    }

    private static FakeApi DeliverablesApi(params DeliverableResponse[] items) => new((r, _) =>
        r.RequestUri!.AbsolutePath.Contains("milestones") ? FakeApi.Ok(Page(Milestone(5)))
        : r.RequestUri.AbsolutePath.EndsWith("/file") ? FakeApi.Ok(new DeliverableFileResponse("https://blob/x?sig", "r.pdf", DateTime.UtcNow.AddMinutes(10)))
        : r.Method == HttpMethod.Get ? FakeApi.Ok(Page(items))
        : FakeApi.Ok(items[0]));

    [Fact]
    public async Task Buttons_follow_the_role_and_the_status_of_the_deliverable()
    {
        var api = DeliverablesApi(Deliverable(9, "REJECTED"), Deliverable(10, "SUBMITTED"));
        var member = new DeliverablesViewModel(api.Client, 1, FakeApi.Researcher, true);
        var office = new DeliverablesViewModel(api.Client, 1, FakeApi.Office, true);
        await Task.WhenAll(member.LoadAsync(), office.LoadAsync());

        member.Selected = member.Items[0];
        Assert.True(member.CanResubmit);
        Assert.False(member.CanVerify);
        member.Selected = member.Items[1];
        Assert.False(member.CanResubmit);

        office.Selected = office.Items[1];
        Assert.True(office.CanVerify);
        Assert.False(office.CanUpload);
        office.Selected = office.Items[0];
        Assert.False(office.CanVerify);
    }

    [Fact]
    public async Task Rejecting_needs_a_reason_and_verifying_sends_the_status()
    {
        var api = DeliverablesApi(Deliverable(10, "SUBMITTED"));
        var vm = new DeliverablesViewModel(api.Client, 1, FakeApi.Office, true);
        await vm.LoadAsync();
        vm.Selected = vm.Items[0];

        await vm.RejectCommand.ExecuteAsync(null);
        Assert.NotEmpty(ErrorsOf(vm, nameof(vm.Reason)));
        Assert.DoesNotContain(api.Calls, c => c.StartsWith("PATCH"));

        vm.Reason = "Blurry scan";
        await vm.RejectCommand.ExecuteAsync(null);
        Assert.Contains("\"reason\":\"Blurry scan\"", api.Requests.Last(r => r.Call.StartsWith("PATCH")).Body);

        vm.Selected = vm.Items[0];
        await vm.VerifyCommand.ExecuteAsync(null);
        Assert.Contains("\"status\":\"VERIFIED\"", api.Requests.Last(r => r.Call.StartsWith("PATCH")).Body);
    }

    [Fact]
    public async Task Upload_is_blocked_on_the_client_for_a_missing_file_and_download_opens_the_link()
    {
        var api = DeliverablesApi(Deliverable(10, "SUBMITTED"));
        string? opened = null;
        var vm = new DeliverablesViewModel(api.Client, 1, FakeApi.Pi, true, url => opened = url);
        await vm.LoadAsync();

        await vm.UploadCommand.ExecuteAsync(null);
        Assert.NotEmpty(ErrorsOf(vm, nameof(vm.Title)));
        Assert.NotEmpty(ErrorsOf(vm, nameof(vm.Type)));
        Assert.NotEmpty(ErrorsOf(vm, nameof(vm.FilePath)));
        Assert.DoesNotContain(api.Calls, c => c.StartsWith("POST"));

        vm.Selected = vm.Items[0];
        await vm.DownloadCommand.ExecuteAsync(null);
        Assert.Equal("https://blob/x?sig", opened);
    }

    [Fact]
    public async Task A_valid_upload_posts_the_file_and_clears_the_form()
    {
        var path = Path.Combine(Path.GetTempPath(), $"{Guid.NewGuid():N}.pdf");
        await File.WriteAllTextAsync(path, "%PDF");
        try
        {
            var api = DeliverablesApi(Deliverable(10, "SUBMITTED"));
            var vm = new DeliverablesViewModel(api.Client, 1, FakeApi.Pi, true);
            await vm.LoadAsync();

            vm.Title = "Final report";
            vm.Type = vm.Types[0];
            vm.FilePath = path;
            await vm.UploadCommand.ExecuteAsync(null);

            Assert.Contains("POST projects/1/deliverables", api.Calls);
            Assert.Equal(string.Empty, vm.FilePath);
            Assert.False(vm.HasErrors);
        }
        finally
        {
            File.Delete(path);
        }
    }

    // ---- Budget ----

    [Fact]
    public async Task The_budget_total_is_compared_with_the_approved_budget_and_lines_stay_above_the_spent_amount()
    {
        var api = new FakeApi((_, _) => FakeApi.Ok(Budget()));
        var vm = new BudgetViewModel(api.Client, 1, FakeApi.Pi, true);
        await vm.LoadAsync();

        Assert.True(vm.CanEdit);
        Assert.Equal(600m, vm.PlannedTotal);
        Assert.Equal(string.Empty, vm.TotalError);

        vm.Lines[1].PlannedText = "600";
        Assert.Contains("above the approved budget", vm.TotalError);
        await vm.SaveCommand.ExecuteAsync(null);
        Assert.DoesNotContain(api.Calls, c => c.StartsWith("PUT"));

        vm.Lines[1].PlannedText = "100";
        vm.Lines[0].PlannedText = "50";
        Assert.NotEmpty(ErrorsOf(vm.Lines[0], nameof(BudgetLineRow.PlannedText)));
        await vm.SaveCommand.ExecuteAsync(null);
        Assert.DoesNotContain(api.Calls, c => c.StartsWith("PUT"));
    }

    [Fact]
    public async Task A_valid_budget_is_saved_and_only_the_PI_of_an_active_project_can_edit()
    {
        var api = new FakeApi((_, _) => FakeApi.Ok(Budget()));
        var vm = new BudgetViewModel(api.Client, 1, FakeApi.Pi, true);
        await vm.LoadAsync();
        vm.Lines[1].PlannedText = "200";

        await vm.SaveCommand.ExecuteAsync(null);

        var put = api.Requests.Single(r => r.Call.StartsWith("PUT"));
        Assert.Contains("\"plannedAmount\":200", put.Body);
        Assert.False(new BudgetViewModel(api.Client, 1, FakeApi.Office, true).CanEdit);
        Assert.False(new BudgetViewModel(api.Client, 1, FakeApi.Pi, false).CanEdit);
    }

    // ---- Expenses ----

    private static FakeApi ExpensesApi(params ExpenseResponse[] items) => new((r, _) =>
        r.RequestUri!.AbsolutePath.Contains("budgets") ? FakeApi.Ok(Budget())
        : r.Method == HttpMethod.Get ? FakeApi.Ok(Page(items))
        : FakeApi.Ok(items[0]));

    [Theory]
    [InlineData("ROLE_PI", "PENDING_PI", true, false, true)]
    [InlineData("ROLE_PI", "PENDING_RO", false, false, false)]
    [InlineData("ROLE_RO", "PENDING_RO", false, true, true)]
    [InlineData("ROLE_RO", "PENDING_PI", false, false, false)]
    [InlineData("ROLE_RES", "PENDING_PI", false, false, false)]
    public async Task Expense_actions_follow_the_role_and_the_status(
        string role, string status, bool confirm, bool approve, bool reject)
    {
        var api = ExpensesApi(Expense(3, status));
        var vm = new ExpensesViewModel(api.Client, 1, ExecutionRoles.From(FakeApi.User(role)), true, _ => true);
        await vm.LoadAsync();

        vm.List.Selected = vm.List.Items[0];

        Assert.Equal(confirm, vm.CanConfirm);
        Assert.Equal(approve, vm.CanApprove);
        Assert.Equal(reject, vm.CanReject);
    }

    [Fact]
    public async Task Nothing_changes_on_a_project_that_is_not_active()
    {
        var api = ExpensesApi(Expense(3, "PENDING_RO"));
        var vm = new ExpensesViewModel(api.Client, 1, FakeApi.Office, false, _ => true);
        await vm.LoadAsync();
        vm.List.Selected = vm.List.Items[0];

        Assert.False(vm.CanApprove);
        Assert.False(vm.CanReject);
        Assert.False(vm.CanCreate);
    }

    [Fact]
    public async Task Creating_an_expense_is_validated_on_the_client_then_posted()
    {
        var api = ExpensesApi(Expense(3, "PENDING_PI"));
        var vm = new ExpensesViewModel(api.Client, 1, FakeApi.Researcher, true, _ => true);
        vm.SetBudgetLines(Budget().Lines);
        await vm.LoadAsync();

        vm.AmountText = "-5";
        await vm.CreateCommand.ExecuteAsync(null);
        Assert.NotEmpty(ErrorsOf(vm, nameof(vm.BudgetLine)));
        Assert.NotEmpty(ErrorsOf(vm, nameof(vm.Description)));
        Assert.NotEmpty(ErrorsOf(vm, nameof(vm.AmountText)));
        Assert.NotEmpty(ErrorsOf(vm, nameof(vm.ExpenseDate)));
        Assert.DoesNotContain(api.Calls, c => c.StartsWith("POST"));

        (vm.BudgetLine, vm.Description, vm.AmountText, vm.ExpenseDate) =
            (vm.BudgetLines[1], "Bus ticket", "1,500,000", new DateTime(2026, 1, 2));
        await vm.CreateCommand.ExecuteAsync(null);

        var post = api.Requests.Single(r => r.Call.StartsWith("POST"));
        Assert.Contains("\"budgetId\":2", post.Body);
        Assert.Contains("\"amount\":1500000", post.Body);
        Assert.Contains("\"expenseDate\":\"2026-01-02\"", post.Body);
        Assert.Equal(string.Empty, vm.Description);
        Assert.False(vm.IsError);
    }

    [Fact]
    public async Task Reject_needs_a_reason_and_approve_refreshes_the_budget()
    {
        var api = ExpensesApi(Expense(3, "PENDING_RO"));
        var budgetReloads = 0;
        var vm = new ExpensesViewModel(api.Client, 1, FakeApi.Office, true, _ => true, () => { budgetReloads++; return Task.CompletedTask; });
        await vm.LoadAsync();
        vm.List.Selected = vm.List.Items[0];

        await vm.RejectCommand.ExecuteAsync(null);
        Assert.NotEmpty(ErrorsOf(vm, nameof(vm.Reason)));
        Assert.DoesNotContain(api.Calls, c => c.StartsWith("PATCH"));

        await vm.ApproveCommand.ExecuteAsync(null);
        Assert.Contains("PATCH expenses/3/approve", api.Calls);
        Assert.Equal(1, budgetReloads);
    }

    [Fact]
    public async Task The_expense_list_pages_filters_and_sorts_on_the_server()
    {
        var api = ExpensesApi(Expense(3, "APPROVED"));
        var vm = new ExpensesViewModel(api.Client, 1, FakeApi.Pi, true, _ => true);
        vm.List.StatusFilter = vm.List.StatusFilters[3];
        vm.List.Search = "bus";

        await vm.LoadAsync();
        await vm.List.SortAsync("amount", true);

        var last = api.Calls.Last();
        Assert.StartsWith("GET projects/1/expenses?", last);
        Assert.Contains("status=APPROVED", last);
        Assert.Contains("search=bus", last);
        Assert.Contains("sortBy=amount&sortDir=desc", last);
        Assert.Contains("pageSize=20", last);
    }

    // ---- SCR-07 container and SCR-06 list ----

    [Fact]
    public async Task Choosing_a_project_loads_its_budget_then_its_expenses_and_feeds_the_form()
    {
        var api = new FakeApi((r, _) => r.RequestUri!.AbsolutePath.EndsWith("/projects") ? FakeApi.Ok(Page(Project))
            : r.RequestUri.AbsolutePath.Contains("budgets") ? FakeApi.Ok(Budget())
            : FakeApi.Ok(Page(Expense(3, "PENDING_PI"))));
        var screen = new BudgetExpensesViewModel(api.Client, FakeApi.User("ROLE_PI"));

        await screen.RefreshAsync();
        await screen.OpenAsync(screen.Projects[0]);

        Assert.Equal(2, screen.Expenses!.BudgetLines.Count);
        Assert.Single(screen.Expenses.List.Items);
        Assert.True(screen.Budget!.CanEdit);
        var calls = api.Calls.ToList();
        Assert.True(calls.IndexOf("GET projects/1/budgets") < calls.FindIndex(c => c.Contains("/expenses?")));
    }

    [Fact]
    public async Task The_project_list_filters_by_status_and_opens_the_workspace_of_the_selected_project()
    {
        var detail = new ProjectDetailResponse(Project, 12, 1_200m, null, []);
        var api = new FakeApi((r, _) => r.RequestUri!.AbsolutePath.EndsWith("/projects/1") ? FakeApi.Ok(detail)
            : r.RequestUri.AbsolutePath.EndsWith("/projects") ? FakeApi.Ok(Page(Project))
            : FakeApi.Ok(Page<MilestoneResponse>()));
        var list = new ProjectsViewModel(api.Client, FakeApi.User("ROLE_PI"), _ => true);
        list.StatusFilter = list.StatusFilters[1];

        await list.LoadAsync();
        await list.OpenAsync(1);

        Assert.Contains(api.Calls, c => c.StartsWith("GET projects?") && c.Contains("status=ACTIVE") && c.Contains("sortBy=startDate&sortDir=desc"));
        var workspace = Assert.IsType<ProjectWorkspaceViewModel>(list.Detail);
        Assert.NotNull(workspace.Milestones);
        Assert.True(workspace.Milestones.CanPlan);
        Assert.Equal(string.Empty, workspace.StatusNotice);
    }
}
