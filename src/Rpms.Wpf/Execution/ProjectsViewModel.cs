using CommunityToolkit.Mvvm.ComponentModel;
using Rpms.Contracts.Auth;
using Rpms.Contracts.Projects;
using Rpms.Wpf.Api;
using Rpms.Wpf.Calls;
using Rpms.Wpf.Reviews;

namespace Rpms.Wpf.Execution;

/// <summary>SCR-06: the projects in the caller's scope and the workspace of the selected one.</summary>
public partial class ProjectsViewModel : PagedListViewModel<ProjectSummaryResponse>
{
    private readonly ExecutionRoles _roles;
    private readonly Action<string>? _openUrl;

    [ObservableProperty]
    private StatusOption _statusFilter;

    public ProjectsViewModel(
        ApiClient api, CurrentUserResponse user, Func<string, bool>? confirm = null, Action<string>? openUrl = null)
        : base(api, "startDate", true, confirm)
    {
        _roles = ExecutionRoles.From(user);
        _openUrl = openUrl;
        _statusFilter = StatusFilters[0];
    }

    public IReadOnlyList<StatusOption> StatusFilters { get; } =
    [
        new("All statuses", null), new("Active", "ACTIVE"), new("Evaluated", "EVALUATED"),
        new("Closed", "CLOSED"), new("Cancelled", "CANCELLED"),
    ];

    protected override string Endpoint => "projects";

    protected override string Filters => StatusFilter.Value is { } status ? $"&status={status}" : string.Empty;

    protected override int IdOf(ProjectSummaryResponse item) => item.ProjectId;

    protected override async Task<DetailViewModel?> CreateDetailAsync(int id)
    {
        var workspace = new ProjectWorkspaceViewModel(Api, id, _roles, Confirm, _openUrl, LoadAsync);
        await workspace.LoadDetailAsync();
        return workspace;
    }
}
