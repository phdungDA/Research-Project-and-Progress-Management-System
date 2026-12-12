using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Rpms.Contracts.Budgets;
using Rpms.Wpf.Api;
using Rpms.Wpf.Calls;
using Rpms.Wpf.Common;

namespace Rpms.Wpf.Execution;

/// <summary>One budget line in the table of SCR-07; the planned amount is typed as text and checked on the client.</summary>
public sealed partial class BudgetLineRow : ValidatableViewModel
{
    private readonly Action _changed;

    [ObservableProperty]
    private string _plannedText;

    public BudgetLineRow(BudgetLineResponse line, Action changed)
    {
        Line = line;
        _plannedText = NumberText.Money(line.PlannedAmount);
        _changed = changed;
    }

    public BudgetLineResponse Line { get; }

    public string Category => Line.Category;

    public decimal Spent => Line.SpentAmount;

    /// <summary>The typed amount, or null when it is not a valid amount.</summary>
    public decimal? Planned => NumberText.TryParseMoney(PlannedText, out var value) ? value : null;

    public decimal Remaining => (Planned ?? Line.PlannedAmount) - Spent;

    partial void OnPlannedTextChanged(string value)
    {
        SetErrors(nameof(PlannedText), Error() is { } error ? [error] : []);
        OnPropertyChanged(nameof(Remaining));
        _changed();
    }

    /// <summary>A line cannot go below what is already spent (BR-03).</summary>
    public string? Error() =>
        Planned is not { } value ? "Enter an amount in VND, for example 50,000,000."
        : value < Spent ? $"At least the amount already spent ({NumberText.Money(Spent)})."
        : null;
}

/// <summary>
/// SCR-07 budget of one project: the lines against the approved budget. Only the PI of an ACTIVE project edits them;
/// the total stays within the approved budget (BR-03).
/// </summary>
public sealed partial class BudgetViewModel : PanelViewModel
{
    private readonly ApiClient _api;
    private readonly int _projectId;
    private readonly bool _canEdit;
    private readonly Action<IReadOnlyList<BudgetLineResponse>> _linesChanged;

    [ObservableProperty]
    private IReadOnlyList<BudgetLineRow> _lines = [];

    [ObservableProperty]
    private decimal _approvedBudget;

    [ObservableProperty]
    private decimal _spentTotal;

    [ObservableProperty]
    private string _totalError = string.Empty;

    public BudgetViewModel(
        ApiClient api, int projectId, ExecutionRoles roles, bool isActive,
        Action<IReadOnlyList<BudgetLineResponse>>? linesChanged = null)
    {
        (_api, _projectId) = (api, projectId);
        _canEdit = roles.IsPi && isActive;
        _linesChanged = linesChanged ?? (_ => { });
    }

    public bool CanEdit => _canEdit;

    public decimal PlannedTotal => Lines.Sum(l => l.Planned ?? 0);

    public string TotalText =>
        $"Planned {NumberText.Money(PlannedTotal)} of {NumberText.Money(ApprovedBudget)} VND approved · "
        + $"spent {NumberText.Money(SpentTotal)} · unallocated {NumberText.Money(ApprovedBudget - PlannedTotal)}";

    public Task LoadAsync() => RunAsync(ReloadAsync);

    private async Task ReloadAsync()
    {
        Apply(await _api.GetBudgetsAsync(_projectId));
    }

    private void Apply(ProjectBudgetResponse budget)
    {
        ApprovedBudget = budget.ApprovedBudget;
        SpentTotal = budget.SpentTotal;
        Lines = budget.Lines.Select(l => new BudgetLineRow(l, OnLineChanged)).ToList();
        OnLineChanged();
        _linesChanged(budget.Lines);
    }

    private void OnLineChanged()
    {
        TotalError = PlannedTotal > ApprovedBudget
            ? $"The total ({NumberText.Money(PlannedTotal)}) is above the approved budget ({NumberText.Money(ApprovedBudget)})."
            : string.Empty;
        OnPropertyChanged(nameof(PlannedTotal));
        OnPropertyChanged(nameof(TotalText));
    }

    [RelayCommand]
    private Task SaveAsync()
    {
        if (!_canEdit || Lines.Any(l => l.Error() is not null) || TotalError.Length > 0)
        {
            Show(TotalError.Length > 0 ? TotalError : "Fix the amounts marked in red first.", isError: true);
            return Task.CompletedTask;
        }

        var request = new UpdateBudgetsRequest(Lines.Select(l => new BudgetLineRequest(l.Category, l.Planned!.Value)).ToList());
        return RunAsync(async () =>
        {
            Apply(await _api.UpdateBudgetsAsync(_projectId, request));
            Show("Budget saved.");
        });
    }

    [RelayCommand]
    private Task ResetAsync() => RunAsync(ReloadAsync);
}
