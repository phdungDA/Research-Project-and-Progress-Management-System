using CommunityToolkit.Mvvm.ComponentModel;
using Rpms.Contracts.Common;
using Rpms.Contracts.Researchers;
using Rpms.Wpf.Api;

namespace Rpms.Wpf.Reviews;

/// <summary>A Reviewer who can be ticked for assignment.</summary>
public partial class ReviewerChoice(ReviewerResponse reviewer, bool selected, Action<ReviewerChoice> changed)
    : ObservableObject
{
    [ObservableProperty]
    private bool _isSelected = selected;

    public ReviewerResponse Reviewer { get; } = reviewer;

    public string Quota => $"{Reviewer.OpenReviews} / {Reviewer.MaxQuota}";

    public bool IsFull => Reviewer.OpenReviews >= Reviewer.MaxQuota;

    partial void OnIsSelectedChanged(bool value) => changed(this);
}

/// <summary>The active reviewers, searched and paged on the server. The ticks are kept across pages.</summary>
public sealed class ReviewerPickerViewModel(ApiClient api) : PagedListViewModel<ReviewerChoice>(api, "fullName", false)
{
    private readonly Dictionary<int, string> _chosen = [];

    public IReadOnlyCollection<int> ChosenIds => _chosen.Keys;

    public string ChosenText => _chosen.Count == 0
        ? "No reviewer selected."
        : $"Selected ({_chosen.Count}): {string.Join(", ", _chosen.Values)}";

    protected override string Endpoint => "reviewers?isActive=true";

    protected override int IdOf(ReviewerChoice item) => item.Reviewer.ReviewerId;

    public void Clear()
    {
        foreach (var item in Items)
        {
            item.IsSelected = false;
        }

        _chosen.Clear();
        OnPropertyChanged(nameof(ChosenText));
    }

    protected override async Task<PagedResult<ReviewerChoice>> FetchAsync(string query)
    {
        var page = await Api.GetAsync<PagedResult<ReviewerResponse>>(query);
        var rows = page.Items
            .Select(r => new ReviewerChoice(r, _chosen.ContainsKey(r.ReviewerId), Tick))
            .ToList();
        return PagedResult<ReviewerChoice>.Create(rows, page.Page, page.PageSize, page.TotalCount);
    }

    private void Tick(ReviewerChoice choice)
    {
        if (choice.IsSelected)
        {
            _chosen[choice.Reviewer.ReviewerId] = choice.Reviewer.FullName;
        }
        else
        {
            _chosen.Remove(choice.Reviewer.ReviewerId);
        }

        OnPropertyChanged(nameof(ChosenText));
    }
}
