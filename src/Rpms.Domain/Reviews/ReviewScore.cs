using Rpms.Domain.Calls;

namespace Rpms.Domain.Reviews;

/// <summary>Score for one criterion in one review (SRS 5.2); 0 ≤ Score ≤ Criterion.MaxScore.</summary>
public class ReviewScore
{
    public int ReviewId { get; set; }
    public int CriterionId { get; set; }
    public decimal Score { get; set; }
    public string? Comment { get; set; }

    public Review? Review { get; set; }
    public Criterion? Criterion { get; set; }
}
