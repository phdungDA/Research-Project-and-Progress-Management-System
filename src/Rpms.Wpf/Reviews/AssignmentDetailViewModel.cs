using System.Net.Http;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Rpms.Contracts.Common;
using Rpms.Contracts.Proposals;
using Rpms.Contracts.Reviews;
using Rpms.Wpf.Api;

namespace Rpms.Wpf.Reviews;

/// <summary>
/// SCR-04, Research Office: the reviews of one proposal and the assignment of reviewers. The API checks conflicts of
/// interest and quotas (BR-01, BR-07) and rejects the whole list when one reviewer fails.
/// </summary>
public partial class AssignmentDetailViewModel : DetailViewModel
{
    private readonly int _proposalId;
    private readonly Func<string, bool> _confirm;
    private readonly Func<Task> _changed;
    private ProposalDetailResponse? _proposal;

    [ObservableProperty]
    private IReadOnlyList<ReviewSummaryResponse> _reviews = [];

    [ObservableProperty]
    private DateTime? _dueDate;

    public AssignmentDetailViewModel(ApiClient api, int proposalId, Func<string, bool> confirm, Func<Task> changed)
        : base(api)
    {
        (_proposalId, _confirm, _changed) = (proposalId, confirm, changed);
        Picker = new ReviewerPickerViewModel(api);
    }

    public ReviewerPickerViewModel Picker { get; }

    public override int RecordId => _proposalId;

    public string Heading => _proposal?.Title ?? string.Empty;

    public string Summary => _proposal is { } p
        ? $"Proposal {p.ProposalId} · {p.Status} · round {p.RoundNo} · {p.CallCode} · PI unit {p.OrgCode}"
        : string.Empty;

    public bool CanAssign => _proposal?.Status is "SUBMITTED" or "UNDER_REVIEW";

    public string Hint => _proposal?.Status == "SUBMITTED"
        ? "First assignment of the round: select at least 2 reviewers."
        : "Under review: add one replacement reviewer at a time.";

    protected override IReadOnlyDictionary<string, string> ApiFields { get; } =
        new Dictionary<string, string> { ["dueDate"] = nameof(DueDate) };

    public Task LoadDetailAsync() => RunAsync(async () =>
    {
        await ReloadAsync();
        await Picker.LoadAsync();
    });

    partial void OnDueDateChanged(DateTime? value) => SetErrors(
        nameof(DueDate), value?.Date < DateTime.Today ? ["The due date must not be in the past."] : []);

    [RelayCommand]
    private Task AssignAsync() => RunAsync(async () =>
    {
        var ids = Picker.ChosenIds.ToList();
        var problem = _proposal?.Status switch
        {
            "SUBMITTED" when ids.Count < 2 => "Select at least 2 reviewers for the first assignment (BR-07).",
            "UNDER_REVIEW" when ids.Count != 1 => "Select exactly 1 replacement reviewer.",
            _ when DueDate?.Date < DateTime.Today => "The due date must not be in the past.",
            _ => null,
        };
        if (problem is not null)
        {
            Show(problem, isError: true);
            return;
        }

        if (!_confirm($"Assign {ids.Count} reviewer(s) to this proposal?"))
        {
            return;
        }

        var due = DueDate is { } date ? DateOnly.FromDateTime(date) : (DateOnly?)null;
        await Api.SendAsync(HttpMethod.Post, $"proposals/{_proposalId}/reviewers", new AssignReviewersRequest(ids, due));

        Picker.Clear();
        await ReloadAsync();
        await Picker.LoadAsync();
        await _changed();
        Show("Reviewers assigned.");
    });

    private async Task ReloadAsync()
    {
        _proposal = await Api.GetAsync<ProposalDetailResponse>($"proposals/{_proposalId}");
        Reviews = (await Api.GetAsync<PagedResult<ReviewSummaryResponse>>(
            $"reviews?proposalId={_proposalId}&pageSize=100&sortBy=assignedAt&sortDir=desc")).Items;
        await LoadHistoryAsync("PROPOSAL", _proposalId);
        OnPropertyChanged(nameof(Heading));
        OnPropertyChanged(nameof(Summary));
        OnPropertyChanged(nameof(CanAssign));
        OnPropertyChanged(nameof(Hint));
    }
}
