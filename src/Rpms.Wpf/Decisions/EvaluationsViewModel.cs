using CommunityToolkit.Mvvm.ComponentModel;
using Rpms.Contracts.Projects;
using Rpms.Wpf.Api;
using Rpms.Wpf.Calls;
using Rpms.Wpf.Reviews;

namespace Rpms.Wpf.Decisions;

/// <summary>SCR-05: the projects of the committee's calls, the running ones first.</summary>
public partial class EvaluationsViewModel : PagedListViewModel<ProjectSummaryResponse>
{
    [ObservableProperty]
    private StatusOption _statusFilter;

    public EvaluationsViewModel(ApiClient api, Func<string, bool>? confirm = null)
        : base(api, "endDate", false, confirm)
    {
        _statusFilter = StatusFilters[0];
    }

    public IReadOnlyList<StatusOption> StatusFilters { get; } =
    [
        new("Active", "ACTIVE"), new("Evaluated", "EVALUATED"), new("Closed", "CLOSED"), new("Cancelled", "CANCELLED"),
    ];

    protected override string Endpoint => "projects";

    protected override string Filters => $"&status={StatusFilter.Value}";

    protected override int IdOf(ProjectSummaryResponse item) => item.ProjectId;

    protected override async Task<DetailViewModel?> CreateDetailAsync(int id)
    {
        var editor = new EvaluationEditorViewModel(Api, id, Confirm, LoadAsync);
        await editor.LoadDetailAsync();
        return editor;
    }
}
