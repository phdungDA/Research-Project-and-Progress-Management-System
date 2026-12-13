using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Rpms.Contracts.Decisions;
using Rpms.Contracts.Proposals;
using Rpms.Contracts.Reviews;
using Rpms.Wpf.Api;
using Rpms.Wpf.Calls;
using Rpms.Wpf.Reviews;

namespace Rpms.Wpf.Decisions;

/// <summary>One review in the score table of SCR-05.</summary>
public sealed record ScoreLine(
    int ReviewId, int RoundNo, string? Reviewer, string Status, decimal? Score, string? Recommendation);

/// <summary>
/// SCR-05: the scores of every round and the decision on the current one (BR-05, BR-08). Approving shows the budget
/// of the project that will be created.
/// </summary>
public partial class DecisionEditorViewModel : DetailViewModel
{
    private readonly int _proposalId;
    private readonly Func<string, bool> _confirm;
    private readonly Func<Task> _changed;
    private readonly Func<DateTime> _today;
    private ProposalDecisionsResponse? _decisions;
    private ProposalDetailResponse? _proposal;
    private int _reviewNumber;

    [ObservableProperty]
    private IReadOnlyList<ScoreLine> _scores = [];

    [ObservableProperty]
    private ScoreLine? _selectedScore;

    [ObservableProperty]
    private ReviewDetailResponse? _review;

    [ObservableProperty]
    private StatusOption? _outcome;

    [ObservableProperty]
    private string _rationale = string.Empty;

    [ObservableProperty]
    private string _approvedBudget = string.Empty;

    [ObservableProperty]
    private DateTime? _startDate;

    [ObservableProperty]
    private IReadOnlyList<PreviewLine> _preview = [];

    public DecisionEditorViewModel(
        ApiClient api, int proposalId, Func<string, bool> confirm, Func<Task> changed, Func<DateTime>? today = null)
        : base(api)
    {
        (_proposalId, _confirm, _changed) = (proposalId, confirm, changed);
        _today = today ?? (() => DateTime.Today);
    }

    /// <summary>The start date offered for an approval: the 1st of next month (SRS 2.3).</summary>
    public DateTime DefaultStartDate
    {
        get
        {
            var today = _today().Date;
            return new DateTime(today.Year, today.Month, 1).AddMonths(1);
        }
    }

    public IReadOnlyList<StatusOption> Outcomes { get; } =
        [new("Approve", "APPROVED"), new("Revision required", "REVISION_REQUIRED"), new("Reject", "REJECTED")];

    public override int RecordId => _proposalId;

    public override bool IsDirty =>
        CanDecide && (Outcome is not null || Rationale.Length > 0 || ApprovedBudget.Length > 0 || StartDate is not null);

    public string Heading => _decisions?.Title ?? string.Empty;

    public string Summary => _decisions is { } d
        ? $"Proposal {d.ProposalId} · {d.Status} · round {d.CurrentRound} · {d.DurationMonths} months · "
          + $"requested {NumberText.Money(d.RequestedBudget)} VND"
        : string.Empty;

    /// <summary>The average of every round and the decision issued on it.</summary>
    public string RoundsText => _decisions is { } d
        ? string.Join(Environment.NewLine, d.Rounds.Select(r =>
            $"Round {r.RoundNo}: average score {(r.AverageScore is { } a ? NumberText.Number(a) : "—")}"
            + (r.Decision is { } x ? $" · {x.Outcome} by {x.CommitteeName}"
                + (x.ApprovedBudget is { } b ? $", approved {NumberText.Money(b)} VND from {x.StartDate:yyyy-MM-dd}" : "")
                + (x.Rationale is { Length: > 0 } why ? $" ({why})" : "") : " · no decision yet")))
        : string.Empty;

    public bool CanDecide => _decisions?.Status == "UNDER_REVIEW";

    private DecisionRoundResponse? CurrentRound => _decisions?.Rounds.FirstOrDefault(r => r.RoundNo == _decisions.CurrentRound);

    private bool ReviewsComplete => CurrentRound is { } round
        && round.Reviews.Count(r => r.Status == "SUBMITTED") >= 2 && round.Reviews.All(r => r.Status != "ASSIGNED");

    public string ReadyText => !CanDecide || ReviewsComplete
        ? string.Empty
        : "A decision needs at least 2 submitted reviews and no review still assigned in this round (BR-08).";

    public bool IsApproval => Outcome?.Value == "APPROVED";

    public string EndDateText => StartDate is { } start && _decisions is { } d
        ? $"Project end date: {BudgetPreview.EndDate(start, d.DurationMonths):yyyy-MM-dd}"
        : string.Empty;

    protected override IReadOnlyDictionary<string, string> ApiFields { get; } = new Dictionary<string, string>
    {
        ["outcome"] = nameof(Outcome),
        ["rationale"] = nameof(Rationale),
        ["approvedBudget"] = nameof(ApprovedBudget),
        ["startDate"] = nameof(StartDate),
    };

    public Task LoadDetailAsync() => RunAsync(ReloadAsync);

    partial void OnSelectedScoreChanged(ScoreLine? value) => _ = ShowReviewAsync(value);

    partial void OnOutcomeChanged(StatusOption? value)
    {
        SetErrors(nameof(Outcome));
        OnPropertyChanged(nameof(IsApproval));
        if (value?.Value == "APPROVED" && StartDate is null)
        {
            StartDate = DefaultStartDate; // the committee can still pick another date
        }
    }

    partial void OnApprovedBudgetChanged(string value)
    {
        var valid = TryBudget(out var amount, out var error);
        SetErrors(nameof(ApprovedBudget), value.Length == 0 || valid ? [] : [error]);
        Preview = valid && _proposal is { } p ? BudgetPreview.Scale(p.BudgetItems, amount) : [];
    }

    partial void OnStartDateChanged(DateTime? value)
    {
        SetErrors(nameof(StartDate));
        OnPropertyChanged(nameof(EndDateText));
    }

    [RelayCommand]
    private Task IssueAsync() => RunAsync(async () =>
    {
        SetErrors(nameof(Outcome), Outcome is null ? ["Choose the outcome."] : []);
        if (Outcome is not { Value: { } outcome })
        {
            Show("Choose the outcome.", isError: true);
            return;
        }

        decimal? budget = null;
        DateOnly? start = null;
        if (outcome == "APPROVED")
        {
            var valid = TryBudget(out var amount, out var error);
            SetErrors(nameof(ApprovedBudget), valid ? [] : [error]);
            SetErrors(nameof(StartDate), StartDate is null ? ["Choose the start date."] : []);
            if (!valid || StartDate is not { } date)
            {
                Show(valid ? "Choose the start date." : error, isError: true);
                return;
            }

            (budget, start) = (amount, DateOnly.FromDateTime(date));
        }

        if (!ReviewsComplete)
        {
            Show("A decision needs at least 2 submitted reviews and no review still assigned (BR-08).", isError: true);
            return;
        }

        if (!_confirm($"Issue the decision \"{Outcome.Label}\"? It cannot be changed afterwards."))
        {
            return;
        }

        var reason = string.IsNullOrWhiteSpace(Rationale) ? null : Rationale.Trim();
        var decision = await Api.PostAsync<DecisionResponse>(
            $"proposals/{_proposalId}/decisions", new DecisionRequest(outcome, reason, budget, start));
        (Outcome, Rationale, ApprovedBudget, StartDate) = (null, string.Empty, string.Empty, null);
        await ReloadAsync();
        await _changed();
        Show(decision.ProjectId is { } project
            ? $"Decision issued. Project {project} was created."
            : "Decision issued.");
    });

    private bool TryBudget(out decimal amount, out string error)
    {
        var requested = _decisions?.RequestedBudget ?? 0;
        if (!NumberText.TryParseMoney(ApprovedBudget, out amount) || amount <= 0)
        {
            error = "Enter an amount above 0.";
            return false;
        }

        error = $"At most the requested budget, {NumberText.Money(requested)} VND (BR-03).";
        return amount <= requested;
    }

    private async Task ReloadAsync()
    {
        _decisions = await Api.GetAsync<ProposalDecisionsResponse>($"proposals/{_proposalId}/decisions");
        _proposal = await Api.GetAsync<ProposalDetailResponse>($"proposals/{_proposalId}");
        Scores = _decisions.Rounds
            .SelectMany(round => round.Reviews.Select(r => new ScoreLine(
                r.ReviewId, round.RoundNo, r.ReviewerName, r.Status, r.TotalScore, r.Recommendation)))
            .ToList();
        await LoadHistoryAsync("PROPOSAL", _proposalId);
        OnPropertyChanged(string.Empty); // every computed property above depends on the loaded rounds
    }

    /// <summary>The comments and criterion scores of the selected review.</summary>
    private async Task ShowReviewAsync(ScoreLine? line)
    {
        var number = ++_reviewNumber;
        Review = null;
        if (line is null)
        {
            return;
        }

        try
        {
            var review = await Api.GetAsync<ReviewDetailResponse>($"reviews/{line.ReviewId}");
            if (number == _reviewNumber)
            {
                Review = review;
            }
        }
        catch (ApiException ex)
        {
            Show(ex.Message, isError: true);
        }
    }
}
