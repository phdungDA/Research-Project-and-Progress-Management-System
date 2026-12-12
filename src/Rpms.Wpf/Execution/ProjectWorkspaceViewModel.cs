using Rpms.Contracts.Projects;
using Rpms.Wpf.Api;
using Rpms.Wpf.Calls;
using Rpms.Wpf.Reviews;

namespace Rpms.Wpf.Execution;

/// <summary>SCR-06 detail of the selected project: its data, milestones and deliverables.</summary>
public sealed class ProjectWorkspaceViewModel : DetailViewModel
{
    private readonly int _projectId;
    private readonly ExecutionRoles _roles;
    private readonly Func<string, bool> _confirm;
    private readonly Action<string>? _openUrl;

    public ProjectWorkspaceViewModel(
        ApiClient api, int projectId, ExecutionRoles roles, Func<string, bool> confirm, Action<string>? openUrl = null)
        : base(api)
    {
        (_projectId, _roles, _confirm, _openUrl) = (projectId, roles, confirm, openUrl);
    }

    public override int RecordId => _projectId;

    public override bool IsDirty => Milestones?.IsDirty ?? false;

    public ProjectDetailResponse? Project { get; private set; }

    public MilestonesViewModel? Milestones { get; private set; }

    public DeliverablesViewModel? Deliverables { get; private set; }

    public string Heading => Project is { } p ? $"{p.Project.ProjectCode} · {p.Project.Title}" : string.Empty;

    public string Summary => Project is { } p
        ? $"{p.Project.Status} · {p.Project.StartDate:yyyy-MM-dd} → {p.Project.EndDate:yyyy-MM-dd} · "
          + $"approved {NumberText.Money(p.Project.ApprovedBudget)} VND · PI {p.Project.PiName ?? "—"}"
        : string.Empty;

    public string StatusNotice => Project is { Project.Status: not "ACTIVE" }
        ? "The project is not ACTIVE: milestones, deliverables and expenses can no longer be changed (BR-10)."
        : string.Empty;

    public Task LoadDetailAsync() => RunAsync(async () =>
    {
        Project = await Api.GetProjectAsync(_projectId);
        var active = Project.Project.Status == "ACTIVE";
        Milestones = new MilestonesViewModel(Api, _projectId, _roles, active, _confirm);
        Deliverables = new DeliverablesViewModel(Api, _projectId, _roles, active, _openUrl);
        OnPropertyChanged(string.Empty);
        await Milestones.LoadAsync();
        await Deliverables.LoadAsync();
    });
}
