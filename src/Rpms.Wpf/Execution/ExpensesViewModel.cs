using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Rpms.Contracts.Budgets;
using Rpms.Contracts.Common;
using Rpms.Contracts.Expenses;
using Rpms.Wpf.Api;
using Rpms.Wpf.Calls;
using Rpms.Wpf.Reviews;

namespace Rpms.Wpf.Execution;

/// <summary>The paged, filtered list of the expenses of one project (server-side paging and sorting).</summary>
public sealed partial class ExpenseListViewModel : PagedListViewModel<ExpenseResponse>
{
    private readonly int _projectId;

    [ObservableProperty]
    private StatusOption _statusFilter;

    [ObservableProperty]
    private StatusOption _categoryFilter;

    public ExpenseListViewModel(ApiClient api, int projectId, Func<string, bool>? confirm = null)
        : base(api, "expenseDate", true, confirm)
    {
        _projectId = projectId;
        _statusFilter = StatusFilters[0];
        _categoryFilter = CategoryFilters[0];
    }

    public IReadOnlyList<StatusOption> StatusFilters { get; } =
    [
        new("All statuses", null), new("Pending PI", "PENDING_PI"), new("Pending RO", "PENDING_RO"),
        new("Approved", "APPROVED"), new("Rejected", "REJECTED"),
    ];

    public IReadOnlyList<StatusOption> CategoryFilters { get; } =
    [
        new("All categories", null), new("Personnel", "PERSONNEL"), new("Equipment", "EQUIPMENT"),
        new("Materials", "MATERIALS"), new("Travel", "TRAVEL"), new("Publication", "PUBLICATION"), new("Other", "OTHER"),
    ];

    protected override string Endpoint => $"projects/{_projectId}/expenses";

    protected override string Filters =>
        (StatusFilter.Value is { } status ? $"&status={status}" : string.Empty)
        + (CategoryFilter.Value is { } category ? $"&category={category}" : string.Empty);

    protected override int IdOf(ExpenseResponse item) => item.ExpenseId;

    protected override Task<PagedResult<ExpenseResponse>> FetchAsync(string query) =>
        Api.GetExpensesAsync(_projectId, query);
}

/// <summary>
/// SCR-07 expenses of one project: members claim, the PI confirms, the Research Office approves; the PI or the
/// Research Office rejects with a reason (SRS 4.4). Actions follow the role and the status of the selected expense.
/// </summary>
public sealed partial class ExpensesViewModel : PanelViewModel
{
    private readonly ApiClient _api;
    private readonly int _projectId;
    private readonly ExecutionRoles _roles;
    private readonly bool _isActive;
    private readonly Func<Task> _changed;

    [ObservableProperty]
    private IReadOnlyList<BudgetLineResponse> _budgetLines = [];

    [ObservableProperty]
    private BudgetLineResponse? _budgetLine;

    [ObservableProperty]
    private string _description = string.Empty;

    [ObservableProperty]
    private string _amountText = string.Empty;

    [ObservableProperty]
    private DateTime? _expenseDate;

    [ObservableProperty]
    private string _invoiceRef = string.Empty;

    [ObservableProperty]
    private string _reason = string.Empty;

    public ExpensesViewModel(
        ApiClient api, int projectId, ExecutionRoles roles, bool isActive, Func<string, bool>? confirm = null,
        Func<Task>? changed = null)
    {
        (_api, _projectId, _roles, _isActive) = (api, projectId, roles, isActive);
        _changed = changed ?? (() => Task.CompletedTask);
        List = new ExpenseListViewModel(api, projectId, confirm);
        SelectedHistory = new StatusHistoryViewModel(api, "EXPENSE");
        List.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(List.Selected))
            {
                NotifyFlags();
                _ = SelectedHistory.LoadAsync(List.Selected?.ExpenseId);
            }
        };
    }

    public ExpenseListViewModel List { get; }

    /// <summary>The status history of the selected expense (SRS 6.1).</summary>
    public StatusHistoryViewModel SelectedHistory { get; }

    public bool CanCreate => _roles.IsMember && _isActive;

    public bool CanConfirm => _roles.IsPi && _isActive && List.Selected?.Status == "PENDING_PI";

    public bool CanApprove => _roles.IsResearchOffice && _isActive && List.Selected?.Status == "PENDING_RO";

    public bool CanReject =>
        _isActive && ((_roles.IsPi && List.Selected?.Status == "PENDING_PI")
                      || (_roles.IsResearchOffice && List.Selected?.Status == "PENDING_RO"));

    protected override IReadOnlyDictionary<string, string> ApiFields { get; } = new Dictionary<string, string>
    {
        ["budgetId"] = nameof(BudgetLine),
        ["description"] = nameof(Description),
        ["amount"] = nameof(AmountText),
        ["expenseDate"] = nameof(ExpenseDate),
        ["invoiceRef"] = nameof(InvoiceRef),
        ["reason"] = nameof(Reason),
    };

    /// <summary>Called when the budget is (re)loaded; the lines fill the list of the form.</summary>
    public void SetBudgetLines(IReadOnlyList<BudgetLineResponse> lines)
    {
        var id = BudgetLine?.BudgetId;
        BudgetLines = lines;
        BudgetLine = lines.FirstOrDefault(l => l.BudgetId == id);
    }

    public Task LoadAsync() => List.LoadAsync();

    partial void OnBudgetLineChanged(BudgetLineResponse? value) => Check(nameof(BudgetLine), LineError(value));

    partial void OnDescriptionChanged(string value) => Check(nameof(Description), DescriptionError(value));

    partial void OnAmountTextChanged(string value) => Check(nameof(AmountText), AmountError(value, out _));

    partial void OnExpenseDateChanged(DateTime? value) => Check(nameof(ExpenseDate), DateError(value));

    partial void OnInvoiceRefChanged(string value) =>
        Check(nameof(InvoiceRef), value.Trim().Length > 100 ? "Invoice reference is at most 100 characters." : null);

    partial void OnReasonChanged(string value) =>
        Check(nameof(Reason), value.Length > 1000 ? "Reason is at most 1000 characters." : null);

    private void NotifyFlags()
    {
        OnPropertyChanged(nameof(CanConfirm));
        OnPropertyChanged(nameof(CanApprove));
        OnPropertyChanged(nameof(CanReject));
    }

    private static string? LineError(BudgetLineResponse? line) => line is null ? "Choose a budget line." : null;

    private static string? DescriptionError(string value) =>
        value.Trim().Length == 0 ? "Description is required."
        : value.Trim().Length > 500 ? "Description is at most 500 characters." : null;

    private static string? AmountError(string text, out decimal amount)
    {
        amount = 0;
        return NumberText.TryParseMoney(text, out amount) && amount > 0
            ? null
            : "Enter an amount above 0 in VND, for example 1,500,000.";
    }

    private static string? DateError(DateTime? value) => value is null ? "Expense date is required." : null;

    [RelayCommand]
    private Task CreateAsync()
    {
        var valid = Check(nameof(BudgetLine), LineError(BudgetLine)) & Check(nameof(Description), DescriptionError(Description))
            & Check(nameof(AmountText), AmountError(AmountText, out _)) & Check(nameof(ExpenseDate), DateError(ExpenseDate))
            & Check(nameof(InvoiceRef), InvoiceRef.Trim().Length > 100 ? "Invoice reference is at most 100 characters." : null);
        if (!valid || !CanCreate)
        {
            return Task.CompletedTask;
        }

        AmountError(AmountText, out var amount);
        var request = new CreateExpenseRequest(
            BudgetLine!.BudgetId, Description.Trim(), amount, DateOnly.FromDateTime(ExpenseDate!.Value),
            InvoiceRef.Trim().Length == 0 ? null : InvoiceRef.Trim());
        return RunAsync(async () =>
        {
            var created = await _api.CreateExpenseAsync(_projectId, request);
            (Description, AmountText, InvoiceRef, ExpenseDate) = (string.Empty, string.Empty, string.Empty, null);
            foreach (var property in new[] { nameof(Description), nameof(AmountText), nameof(ExpenseDate) })
            {
                SetErrors(property);
            }

            await List.LoadAsync();
            Show($"Expense of {NumberText.Money(created.Amount)} VND created ({created.Status}).");
        });
    }

    [RelayCommand]
    private Task ConfirmAsync() => CanConfirm && List.Selected is { } expense
        ? ActAsync(() => _api.ConfirmExpenseAsync(expense.ExpenseId), "confirmed")
        : Task.CompletedTask;

    [RelayCommand]
    private Task ApproveAsync() => CanApprove && List.Selected is { } expense
        ? ActAsync(() => _api.ApproveExpenseAsync(expense.ExpenseId), "approved")
        : Task.CompletedTask;

    [RelayCommand]
    private Task RejectAsync()
    {
        if (!CanReject || List.Selected is not { } expense
            || !Check(nameof(Reason), Reason.Trim().Length == 0 ? "A reason is required to reject." : null))
        {
            return Task.CompletedTask;
        }

        return ActAsync(() => _api.RejectExpenseAsync(expense.ExpenseId, new RejectExpenseRequest(Reason.Trim())), "rejected");
    }

    private Task ActAsync(Func<Task<ExpenseResponse>> call, string verb) => RunAsync(async () =>
    {
        var expense = await call();
        Reason = string.Empty;
        await List.LoadAsync();
        await _changed(); // an approval changes the spent amounts of the budget
        Show($"Expense {expense.ExpenseId} {verb} ({expense.Status}).");
    });
}
