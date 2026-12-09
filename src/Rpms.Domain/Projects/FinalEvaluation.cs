using Rpms.Domain.Enums;

namespace Rpms.Domain.Projects;

/// <summary>Final evaluation of a project (SRS 5.2); Grade is computed from Score.</summary>
public class FinalEvaluation
{
    public int EvaluationId { get; set; }
    public int ProjectId { get; set; }
    public int CommitteeUserId { get; set; }
    public decimal Score { get; set; }
    public EvaluationGrade Grade { get; set; }
    public string? Comments { get; set; }
    public DateTime EvaluatedAt { get; set; }

    public Project? Project { get; set; }
}
