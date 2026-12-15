using Rpms.Contracts.Common;

namespace Rpms.Contracts.Reviews;

/// <summary>Body of POST /api/v1/proposals/{id}/reviewers: at least 2 on the first assignment of a round, then 1 at a time.</summary>
public sealed record AssignReviewersRequest(IReadOnlyList<int> ReviewerIds, DateOnly? DueDate = null);

/// <summary>Query of GET /api/v1/reviews; search matches the proposal title.</summary>
public class ReviewListQuery : ListQuery
{
    /// <summary>ASSIGNED, SUBMITTED or DECLINED.</summary>
    public string? Status { get; set; }

    public int? ProposalId { get; set; }

    public int? RoundNo { get; set; }
}

/// <summary>Reviewer fields are null when the caller sees the review as the PI of the proposal (blind review).</summary>
public sealed record ReviewSummaryResponse(
    int ReviewId,
    int ProposalId,
    string ProposalTitle,
    string CallCode,
    int RoundNo,
    int? ReviewerId,
    string? ReviewerName,
    string Status,
    DateTime AssignedAt,
    DateOnly? DueDate,
    DateTime? CoiConfirmedAt,
    DateTime? SubmittedAt,
    decimal? TotalScore,
    string? Recommendation);

public sealed record ReviewCriterionResponse(
    int CriterionId,
    string Name,
    string? Description,
    decimal WeightPercent,
    decimal MaxScore,
    decimal? Score,
    string? Comment);

/// <summary>
/// One review with the criteria of the call. Scores and comments of a review that is not submitted are only
/// returned to its own reviewer. The full proposal is read from GET /proposals/{id} after confirming no COI.
/// </summary>
public sealed record ReviewDetailResponse(
    ReviewSummaryResponse Review,
    string ResearchField,
    string? PiName,
    string OrgCode,
    string? Comments,
    string? DeclineReason,
    string? DeclineNote,
    IReadOnlyList<ReviewCriterionResponse> Criteria);

public sealed record CriterionScoreRequest(int CriterionId, decimal Score, string? Comment = null);

/// <summary>Body of PUT /api/v1/reviews/{id}/scores: the whole draft; it replaces what was saved before.</summary>
public sealed record SaveScoresRequest(
    IReadOnlyList<CriterionScoreRequest> Scores,
    string? Comments = null,
    string? Recommendation = null);

/// <summary>Body of POST /api/v1/reviews/{id}/decline; Reason is COI or OTHER.</summary>
public sealed record DeclineReviewRequest(string Reason, string? Note = null);
