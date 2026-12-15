using Rpms.Contracts.Common;

namespace Rpms.Contracts.Projects;

/// <summary>Query of GET /api/v1/projects; from/to filter on the start date, search matches title or project code.</summary>
public class ProjectListQuery : ListQuery
{
    /// <summary>ACTIVE, EVALUATED, CLOSED or CANCELLED.</summary>
    public string? Status { get; set; }

    public int? CallId { get; set; }

    public int? OrgId { get; set; }

    public string? ResearchField { get; set; }

    public DateOnly? From { get; set; }

    public DateOnly? To { get; set; }
}

public sealed record ProjectSummaryResponse(
    int ProjectId,
    string ProjectCode,
    int ProposalId,
    string Title,
    int CallId,
    string CallCode,
    int OrgId,
    string OrgCode,
    string? PiName,
    string ResearchField,
    string Status,
    DateOnly StartDate,
    DateOnly EndDate,
    decimal ApprovedBudget);

public sealed record ProjectMemberResponse(int ResearcherId, string FullName, string Email, string OrgCode, bool IsPi);

/// <summary>One project. Milestones, budgets, expenses and deliverables have their own endpoints.</summary>
public sealed record ProjectDetailResponse(
    ProjectSummaryResponse Project,
    int DurationMonths,
    decimal RequestedBudget,
    string? CancelReason,
    IReadOnlyList<ProjectMemberResponse> Members,
    FinalEvaluationResponse? Evaluation = null);

/// <summary>Body of POST /api/v1/projects/{id}/evaluation; the grade is computed from the score.</summary>
public sealed record FinalEvaluationRequest(decimal? Score, string? Comments = null);

/// <summary>Body of PATCH /api/v1/projects/{id}/cancel.</summary>
public sealed record CancelProjectRequest(string Reason);

/// <summary>Grade is EXCELLENT, GOOD, PASS or FAIL (SRS 5.2).</summary>
public sealed record FinalEvaluationResponse(
    int EvaluationId,
    int ProjectId,
    decimal Score,
    string Grade,
    string? Comments,
    int CommitteeUserId,
    string? CommitteeName,
    DateTime EvaluatedAt);
