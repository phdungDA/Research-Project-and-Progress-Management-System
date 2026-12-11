using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Rpms.Contracts.Proposals;
using Rpms.Contracts.Reviews;
using Rpms.Wpf.Api;
using Rpms.Wpf.Calls;

namespace Rpms.Wpf.Reviews;

/// <summary>
/// SCR-04, Reviewer: confirm no conflict of interest or decline, score every criterion and submit. The full proposal
/// is shown only after the confirmation.
/// </summary>
public partial class ReviewEditorViewModel : DetailViewModel
{
    private readonly int _reviewId;
    private readonly Func<string, bool> _confirm;
    private readonly Func<Task> _changed;
    private ReviewDetailResponse? _review;
    private bool _dirty;

    [ObservableProperty]
    private IReadOnlyList<ScoreRow> _scores = [];

    [ObservableProperty]
    private string _comments = string.Empty;

    [ObservableProperty]
    private StatusOption? _recommendation;

    [ObservableProperty]
    private StatusOption? _declineReason;

    [ObservableProperty]
    private string _declineNote = string.Empty;

    [ObservableProperty]
    private ProposalDetailResponse? _proposal;

    public ReviewEditorViewModel(ApiClient api, int reviewId, Func<string, bool> confirm, Func<Task> changed)
        : base(api)
    {
        (_reviewId, _confirm, _changed) = (reviewId, confirm, changed);
    }

    public IReadOnlyList<StatusOption> Recommendations { get; } =
        [new("Fund", "FUND"), new("Revise", "REVISE"), new("Reject", "REJECT")];

    public IReadOnlyList<StatusOption> DeclineReasons { get; } =
        [new("Conflict of interest", "COI"), new("Other reason", "OTHER")];

    public override int RecordId => _reviewId;

    public override bool IsDirty => _dirty;

    private ReviewSummaryResponse? Row => _review?.Review;

    public string Heading => Row?.ProposalTitle ?? string.Empty;

    public string Summary => _review is { } r
        ? $"Review {_reviewId} · {r.Review.Status} · round {r.Review.RoundNo} · {r.Review.CallCode} · "
          + $"PI {r.PiName} ({r.OrgCode})" + (r.Review.DueDate is { } due ? $" · due {due:yyyy-MM-dd}" : string.Empty)
        : string.Empty;

    public string DeclineText =>
        _review?.DeclineReason is { } reason ? $"Declined ({reason}) {_review.DeclineNote}" : string.Empty;

    public bool IsOpen => Row?.Status == "ASSIGNED";

    public bool IsConfirmed => Row?.CoiConfirmedAt is not null;

    public bool CanConfirm => IsOpen && !IsConfirmed;

    public bool CanScore => IsOpen && IsConfirmed;

    public bool IsReadOnly => !CanScore;

    /// <summary>Live total of SRS 6.3; the API computes the stored value.</summary>
    public string TotalText
    {
        get
        {
            if (Row?.TotalScore is { } stored)
            {
                return $"Total score: {NumberText.Number(stored)} / 100";
            }

            var total = Scores.Sum(s => s.Value is { } v ? v * s.Criterion.WeightPercent / s.Criterion.MaxScore : 0m);
            var missing = Scores.Count(s => s.Value is null);
            return $"Total score: {NumberText.Number(Math.Round(total, 2, MidpointRounding.AwayFromZero))} / 100"
                + (missing > 0 ? $" ({missing} criteria not scored)" : string.Empty);
        }
    }

    protected override IReadOnlyDictionary<string, string> ApiFields { get; } = new Dictionary<string, string>
    {
        ["comments"] = nameof(Comments),
        ["recommendation"] = nameof(Recommendation),
        ["reason"] = nameof(DeclineReason),
        ["note"] = nameof(DeclineNote),
    };

    public Task LoadDetailAsync() => RunAsync(async () =>
        await ShowAsync(await Api.GetAsync<ReviewDetailResponse>($"reviews/{_reviewId}")));

    partial void OnCommentsChanged(string value)
    {
        SetErrors(nameof(Comments));
        _dirty = true;
    }

    partial void OnRecommendationChanged(StatusOption? value)
    {
        SetErrors(nameof(Recommendation));
        _dirty = true;
    }

    partial void OnDeclineReasonChanged(StatusOption? value) => SetErrors(nameof(DeclineReason));

    [RelayCommand]
    private Task AcceptAsync() => RunAsync(async () =>
    {
        if (!_confirm("Confirm that you have no conflict of interest with this proposal?"))
        {
            return;
        }

        await ShowAsync(await Api.PostAsync<ReviewDetailResponse>($"reviews/{_reviewId}/accept"));
        await _changed();
        Show("Confirmed. You can now read the proposal and score it.");
    });

    [RelayCommand]
    private Task DeclineAsync() => RunAsync(async () =>
    {
        SetErrors(nameof(DeclineReason), DeclineReason is null ? ["Choose a reason."] : []);
        if (DeclineReason is not { Value: { } reason })
        {
            Show("Choose why you decline.", isError: true);
            return;
        }

        if (!_confirm("Decline this review? This cannot be undone."))
        {
            return;
        }

        var note = string.IsNullOrWhiteSpace(DeclineNote) ? null : DeclineNote.Trim();
        await ShowAsync(await Api.PostAsync<ReviewDetailResponse>(
            $"reviews/{_reviewId}/decline", new DeclineReviewRequest(reason, note)));
        await _changed();
        Show("Review declined.");
    });

    [RelayCommand]
    private Task SaveAsync() => RunAsync(async () =>
    {
        if (!Valid(complete: false))
        {
            return;
        }

        await ShowAsync(await SaveDraftAsync());
        Show("Draft saved.");
    });

    [RelayCommand]
    private Task SubmitAsync() => RunAsync(async () =>
    {
        if (!Valid(complete: true) || !_confirm("Submit this review? It cannot be changed afterwards."))
        {
            return;
        }

        await SaveDraftAsync();
        await ShowAsync(await Api.PostAsync<ReviewDetailResponse>($"reviews/{_reviewId}/submit"));
        await _changed();
        Show("Review submitted.");
    });

    private bool Valid(bool complete)
    {
        if (Scores.Any(s => s.HasErrors))
        {
            Show("Correct the scores marked in red.", isError: true);
            return false;
        }

        if (!complete)
        {
            return true;
        }

        SetErrors(nameof(Comments), string.IsNullOrWhiteSpace(Comments) ? ["Write a comment."] : []);
        SetErrors(nameof(Recommendation), Recommendation is null ? ["Choose a recommendation."] : []);
        if (Scores.Any(s => s.Value is null) || string.IsNullOrWhiteSpace(Comments) || Recommendation is null)
        {
            Show("Submitting needs a score for every criterion, a recommendation and a comment.", isError: true);
            return false;
        }

        return true;
    }

    private Task<ReviewDetailResponse> SaveDraftAsync()
    {
        var scores = Scores
            .Where(s => s.Value is not null)
            .Select(s => new CriterionScoreRequest(
                s.Criterion.CriterionId, s.Value!.Value, string.IsNullOrWhiteSpace(s.Comment) ? null : s.Comment.Trim()))
            .ToList();
        var request = new SaveScoresRequest(
            scores, string.IsNullOrWhiteSpace(Comments) ? null : Comments.Trim(), Recommendation?.Value);
        return Api.PutAsync<ReviewDetailResponse>($"reviews/{_reviewId}/scores", request);
    }

    private async Task ShowAsync(ReviewDetailResponse review)
    {
        _review = review;
        Scores = review.Criteria.Select(c => new ScoreRow(c, OnScoreChanged)).ToList();
        Comments = review.Comments ?? string.Empty;
        Recommendation = Recommendations.FirstOrDefault(o => o.Value == review.Review.Recommendation);
        _dirty = false;
        OnPropertyChanged(string.Empty); // every computed property above depends on the review

        // SRS 4.4: the proposal is readable by an assigned Reviewer only after the confirmation.
        Proposal = review.Review.CoiConfirmedAt is not null && review.Review.Status != "DECLINED"
            ? await Api.GetAsync<ProposalDetailResponse>($"proposals/{review.Review.ProposalId}")
            : null;
        await LoadHistoryAsync("REVIEW", _reviewId);
    }

    private void OnScoreChanged()
    {
        _dirty = true;
        OnPropertyChanged(nameof(TotalText));
    }
}
