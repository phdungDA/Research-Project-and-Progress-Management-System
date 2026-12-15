using CommunityToolkit.Mvvm.ComponentModel;
using Rpms.Contracts.Proposals;
using Rpms.Wpf.Api;
using Rpms.Wpf.Calls;
using Rpms.Wpf.Reviews;

namespace Rpms.Wpf.Decisions;

/// <summary>SCR-05: the proposals of the committee's calls, those under review first.</summary>
public partial class DecisionsViewModel : PagedListViewModel<ProposalSummaryResponse>
{
    [ObservableProperty]
    private StatusOption _statusFilter;

    public DecisionsViewModel(ApiClient api, Func<string, bool>? confirm = null)
        : base(api, "submittedAt", false, confirm)
    {
        _statusFilter = StatusFilters[0];
    }

    public IReadOnlyList<StatusOption> StatusFilters { get; } =
    [
        new("Under review", "UNDER_REVIEW"), new("Revision required", "REVISION_REQUIRED"),
        new("Approved", "APPROVED"), new("Rejected", "REJECTED"),
    ];

    protected override string Endpoint => "proposals";

    protected override string Filters => $"&status={StatusFilter.Value}";

    protected override int IdOf(ProposalSummaryResponse item) => item.ProposalId;

    protected override async Task<DetailViewModel?> CreateDetailAsync(int id)
    {
        var editor = new DecisionEditorViewModel(Api, id, Confirm, LoadAsync);
        await editor.LoadDetailAsync();
        return editor;
    }
}
