using CommunityToolkit.Mvvm.ComponentModel;
using Rpms.Contracts.Reviews;
using Rpms.Wpf.Api;
using Rpms.Wpf.Calls;

namespace Rpms.Wpf.Reviews;

/// <summary>SCR-04, Reviewer: the reviews in the caller's scope.</summary>
public partial class MyReviewsViewModel : PagedListViewModel<ReviewSummaryResponse>
{
    [ObservableProperty]
    private StatusOption _statusFilter;

    public MyReviewsViewModel(ApiClient api, Func<string, bool>? confirm = null)
        : base(api, "assignedAt", true, confirm)
    {
        _statusFilter = StatusFilters[0];
    }

    public IReadOnlyList<StatusOption> StatusFilters { get; } =
        [new("All statuses", null), new("Assigned", "ASSIGNED"), new("Submitted", "SUBMITTED"), new("Declined", "DECLINED")];

    protected override string Endpoint => "reviews";

    protected override string Filters => StatusFilter.Value is { } status ? $"&status={status}" : string.Empty;

    protected override int IdOf(ReviewSummaryResponse item) => item.ReviewId;

    protected override async Task<DetailViewModel?> CreateDetailAsync(int id)
    {
        var editor = new ReviewEditorViewModel(Api, id, Confirm, LoadAsync);
        await editor.LoadDetailAsync();
        return editor;
    }
}
