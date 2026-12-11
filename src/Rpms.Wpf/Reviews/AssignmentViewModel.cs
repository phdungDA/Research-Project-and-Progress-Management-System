using CommunityToolkit.Mvvm.ComponentModel;
using Rpms.Contracts.Proposals;
using Rpms.Wpf.Api;
using Rpms.Wpf.Calls;

namespace Rpms.Wpf.Reviews;

/// <summary>SCR-04, Research Office: the proposals waiting for reviewers or under review.</summary>
public partial class AssignmentViewModel : PagedListViewModel<ProposalSummaryResponse>
{
    [ObservableProperty]
    private StatusOption _statusFilter;

    public AssignmentViewModel(ApiClient api, Func<string, bool>? confirm = null)
        : base(api, "submittedAt", false, confirm)
    {
        _statusFilter = StatusFilters[0];
    }

    public IReadOnlyList<StatusOption> StatusFilters { get; } =
        [new("Submitted", "SUBMITTED"), new("Under review", "UNDER_REVIEW")];

    protected override string Endpoint => "proposals";

    protected override string Filters => $"&status={StatusFilter.Value}";

    protected override int IdOf(ProposalSummaryResponse item) => item.ProposalId;

    protected override async Task<DetailViewModel?> CreateDetailAsync(int id)
    {
        var detail = new AssignmentDetailViewModel(Api, id, Confirm, LoadAsync);
        await detail.LoadDetailAsync();
        return detail;
    }
}
