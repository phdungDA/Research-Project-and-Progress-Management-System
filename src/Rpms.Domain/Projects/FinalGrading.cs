using Rpms.Domain.Enums;

namespace Rpms.Domain.Projects;

/// <summary>Grade of a final evaluation, computed from its score (SRS 5.2).</summary>
public static class FinalGrading
{
    public static EvaluationGrade Of(decimal score) => score switch
    {
        >= 90 => EvaluationGrade.Excellent,
        >= 75 => EvaluationGrade.Good,
        >= 50 => EvaluationGrade.Pass,
        _ => EvaluationGrade.Fail,
    };
}
