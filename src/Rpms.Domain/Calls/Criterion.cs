namespace Rpms.Domain.Calls;

/// <summary>Scoring criterion of a call (SRS 5.1 #06). Weights of a call sum to 100 (BR-06).</summary>
public class Criterion
{
    public int CriterionId { get; set; }
    public int CallId { get; set; }
    public string Name { get; set; } = string.Empty;
    public string? Description { get; set; }
    public decimal WeightPercent { get; set; }
    public decimal MaxScore { get; set; }

    public Call? Call { get; set; }
}
