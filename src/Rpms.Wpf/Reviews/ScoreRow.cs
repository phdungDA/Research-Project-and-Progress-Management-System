using CommunityToolkit.Mvvm.ComponentModel;
using Rpms.Contracts.Reviews;
using Rpms.Wpf.Calls;
using Rpms.Wpf.Common;

namespace Rpms.Wpf.Reviews;

/// <summary>The score of one criterion being typed.</summary>
public partial class ScoreRow : ValidatableViewModel
{
    private readonly Action _changed;

    [ObservableProperty]
    private string _score;

    [ObservableProperty]
    private string _comment;

    public ScoreRow(ReviewCriterionResponse criterion, Action changed)
    {
        Criterion = criterion;
        _score = criterion.Score is { } value ? NumberText.Number(value) : string.Empty;
        _comment = criterion.Comment ?? string.Empty;
        _changed = changed;
    }

    public ReviewCriterionResponse Criterion { get; }

    public string Label =>
        $"{Criterion.Name} (weight {NumberText.Number(Criterion.WeightPercent)}%, 0 – {NumberText.Number(Criterion.MaxScore)})";

    /// <summary>The typed score when it is a valid number for this criterion.</summary>
    public decimal? Value =>
        NumberText.TryParseDecimal(Score, out var value) && value <= Criterion.MaxScore ? value : null;

    partial void OnScoreChanged(string value)
    {
        SetErrors(nameof(Score), string.IsNullOrWhiteSpace(value) || Value is not null
            ? []
            : [$"Enter a number from 0 to {NumberText.Number(Criterion.MaxScore)}, at most 2 decimals."]);
        _changed();
    }

    partial void OnCommentChanged(string value) => _changed();
}
