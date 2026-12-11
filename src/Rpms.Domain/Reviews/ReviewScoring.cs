namespace Rpms.Domain.Reviews;

/// <summary>Review score formula (SRS 6.3).</summary>
public static class ReviewScoring
{
    /// <summary>total_score = Σ (score / max_score × weight_percent), rounded to 2 decimals.</summary>
    public static decimal Total(IEnumerable<(decimal Score, decimal MaxScore, decimal WeightPercent)> scores) =>
        Math.Round(
            scores.Sum(s => s.Score * s.WeightPercent / s.MaxScore),
            2,
            MidpointRounding.AwayFromZero);
}
