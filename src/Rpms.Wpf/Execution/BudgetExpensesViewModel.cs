using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Rpms.Contracts.Auth;
using Rpms.Contracts.Projects;
using Rpms.Wpf.Api;

namespace Rpms.Wpf.Execution;

/// <summary>SCR-07: choose a project, then work on its budget and expenses.</summary>
public sealed partial class BudgetExpensesViewModel : ObservableObject
{
    private readonly ApiClient _api;
    private readonly ExecutionRoles _roles;
    private readonly Func<string, bool>? _confirm;
    private int _loadNumber;

    [ObservableProperty]
    private IReadOnlyList<ProjectSummaryResponse> _projects = [];

    [ObservableProperty]
    private ProjectSummaryResponse? _selectedProject;

    [ObservableProperty]
    private BudgetViewModel? _budget;

    [ObservableProperty]
    private ExpensesViewModel? _expenses;

    [ObservableProperty]
    private string? _error;

    public BudgetExpensesViewModel(ApiClient api, CurrentUserResponse user, Func<string, bool>? confirm = null)
    {
        (_api, _confirm) = (api, confirm);
        _roles = ExecutionRoles.From(user);
    }

    public string StatusNotice => SelectedProject is { Status: not "ACTIVE" }
        ? "The project is not ACTIVE: budget and expenses are read-only (BR-10)."
        : string.Empty;

    [RelayCommand]
    public async Task RefreshAsync()
    {
        try
        {
            Error = null;
            var page = await _api.GetProjectsAsync("pageSize=100&sortBy=projectCode");
            var id = SelectedProject?.ProjectId;
            Projects = page.Items;
            SelectedProject = Projects.FirstOrDefault(p => p.ProjectId == id) ?? SelectedProject;
        }
        catch (ApiException ex)
        {
            Error = ex.Message;
        }
    }

    partial void OnSelectedProjectChanged(ProjectSummaryResponse? value)
    {
        OnPropertyChanged(nameof(StatusNotice));
        _ = OpenAsync(value);
    }

    /// <summary>Loads the budget first (its lines feed the expense form), then the expenses.</summary>
    public async Task OpenAsync(ProjectSummaryResponse? project)
    {
        var number = ++_loadNumber;
        if (project is null)
        {
            (Budget, Expenses) = (null, null);
            return;
        }

        var active = project.Status == "ACTIVE";
        ExpensesViewModel? expenses = null;
        var budget = new BudgetViewModel(_api, project.ProjectId, _roles, active, lines => expenses?.SetBudgetLines(lines));
        expenses = new ExpensesViewModel(_api, project.ProjectId, _roles, active, _confirm, budget.LoadAsync);
        (Budget, Expenses) = (budget, expenses);
        await budget.LoadAsync();
        if (number == _loadNumber)
        {
            await expenses.LoadAsync();
        }
    }
}
