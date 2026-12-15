using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Rpms.Contracts.Projects;
using Rpms.Wpf.Api;
using Rpms.Wpf.Calls;
using Rpms.Wpf.Reviews;

namespace Rpms.Wpf.Execution;

/// <summary>
/// SCR-06 detail of the selected project: its data, milestones, deliverables and status history. The Research Office
/// closes an EVALUATED project and cancels an ACTIVE one with a reason (SRS 2.2).
/// </summary>
public sealed partial class ProjectWorkspaceViewModel : DetailViewModel
{
    private readonly int _projectId;
    private readonly ExecutionRoles _roles;
    private readonly Func<string, bool> _confirm;
    private readonly Action<string>? _openUrl;
    private readonly Func<Task> _changed;

    [ObservableProperty]
    private string _cancelReason = string.Empty;

    public ProjectWorkspaceViewModel(
        ApiClient api, int projectId, ExecutionRoles roles, Func<string, bool> confirm, Action<string>? openUrl = null,
        Func<Task>? changed = null)
        : base(api)
    {
        (_projectId, _roles, _confirm, _openUrl) = (projectId, roles, confirm, openUrl);
        _changed = changed ?? (() => Task.CompletedTask);
    }

    public override int RecordId => _projectId;

    public override bool IsDirty => (Milestones?.IsDirty ?? false) || CancelReason.Trim().Length > 0;

    public ProjectDetailResponse? Project { get; private set; }

    public MilestonesViewModel? Milestones { get; private set; }

    public DeliverablesViewModel? Deliverables { get; private set; }

    public string Heading => Project is { } p ? $"{p.Project.ProjectCode} · {p.Project.Title}" : string.Empty;

    public string Summary => Project is { } p
        ? $"{p.Project.Status} · {p.Project.StartDate:yyyy-MM-dd} → {p.Project.EndDate:yyyy-MM-dd} · "
          + $"approved {NumberText.Money(p.Project.ApprovedBudget)} VND · PI {p.Project.PiName ?? "—"}"
          + (p.CancelReason is { } reason ? $" · cancelled: {reason}" : string.Empty)
        : string.Empty;

    public string StatusNotice => Project is { Project.Status: not "ACTIVE" }
        ? "The project is not ACTIVE: milestones, deliverables and expenses can no longer be changed (BR-10)."
        : string.Empty;

    /// <summary>EVALUATED → CLOSED by the Research Office.</summary>
    public bool CanClose => _roles.IsResearchOffice && Project?.Project.Status == "EVALUATED";

    /// <summary>ACTIVE → CANCELLED by the Research Office, with a reason.</summary>
    public bool CanCancel => _roles.IsResearchOffice && Project?.Project.Status == "ACTIVE";

    /// <summary>True when the Research Office has an action on this project.</summary>
    public bool HasLifecycleActions => CanClose || CanCancel;

    protected override IReadOnlyDictionary<string, string> ApiFields { get; } = new Dictionary<string, string>
    {
        ["reason"] = nameof(CancelReason),
    };

    public Task LoadDetailAsync() => RunAsync(ReloadAsync);

    partial void OnCancelReasonChanged(string value) => CheckReason(ReasonError(value, required: false));

    [RelayCommand]
    private Task CloseProjectAsync()
    {
        if (!CanClose || Project is not { } p
            || !_confirm($"Close project {p.Project.ProjectCode}? A closed project cannot be changed any more."))
        {
            return Task.CompletedTask;
        }

        return RunAsync(async () =>
        {
            await Api.PatchAsync<ProjectDetailResponse>($"projects/{_projectId}/close");
            await ReloadAsync();
            await _changed();
            Show($"Project {p.Project.ProjectCode} closed.");
        });
    }

    [RelayCommand]
    private Task CancelProjectAsync()
    {
        var error = ReasonError(CancelReason, required: true);
        CheckReason(error);
        if (!CanCancel || Project is not { } p || error is not null
            || !_confirm($"Cancel project {p.Project.ProjectCode}? Its pending expenses will be rejected."))
        {
            return Task.CompletedTask;
        }

        return RunAsync(async () =>
        {
            await Api.PatchAsync<ProjectDetailResponse>(
                $"projects/{_projectId}/cancel", new CancelProjectRequest(CancelReason.Trim()));
            CancelReason = string.Empty;
            await ReloadAsync();
            await _changed();
            Show($"Project {p.Project.ProjectCode} cancelled; its pending expenses were rejected.");
        });
    }

    private async Task ReloadAsync()
    {
        Project = await Api.GetProjectAsync(_projectId);
        var active = Project.Project.Status == "ACTIVE";
        Milestones = new MilestonesViewModel(Api, _projectId, _roles, active, _confirm);
        Deliverables = new DeliverablesViewModel(Api, _projectId, _roles, active, _openUrl);
        OnPropertyChanged(string.Empty);
        await Milestones.LoadAsync();
        await Deliverables.LoadAsync();
        await LoadHistoryAsync("PROJECT", _projectId);
    }

    private void CheckReason(string? error) => SetErrors(nameof(CancelReason), error is null ? [] : [error]);

    private static string? ReasonError(string value, bool required) =>
        required && value.Trim().Length == 0 ? "A reason is required to cancel the project."
        : value.Trim().Length > 1000 ? "Reason is at most 1000 characters." : null;
}
