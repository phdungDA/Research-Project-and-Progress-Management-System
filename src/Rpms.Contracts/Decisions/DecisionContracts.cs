namespace Rpms.Contracts.Decisions;

/// <summary>
/// Body of POST /api/v1/proposals/{id}/decisions. Outcome is APPROVED, REVISION_REQUIRED or REJECTED;
/// ApprovedBudget and StartDate are required for APPROVED and must be omitted otherwise.
/// </summary>
public sealed record DecisionRequest(
    string Outcome,
    string? Rationale = null,
    decimal? ApprovedBudget = null,
    DateOnly? StartDate = null);

/// <summary><c>ProjectId</c> is the project created by an APPROVED decision.</summary>
public sealed record DecisionResponse(
    int DecisionId,
    int ProposalId,
    int RoundNo,
    string Outcome,
    decimal? ApprovedBudget,
    DateOnly? StartDate,
    string? Rationale,
    int CommitteeUserId,
    string? CommitteeName,
    DateTime DecidedAt,
    int? ProjectId);

/// <summary>One review of a round. Reviewer fields are null for the PI (blind review).</summary>
public sealed record RoundReviewResponse(
    int ReviewId,
    int? ReviewerId,
    string? ReviewerName,
    string Status,
    decimal? TotalScore,
    string? Recommendation);

/// <summary><c>AverageScore</c> is the mean total_score of the SUBMITTED reviews (SRS 6.3).</summary>
public sealed record DecisionRoundResponse(
    int RoundNo,
    decimal? AverageScore,
    IReadOnlyList<RoundReviewResponse> Reviews,
    DecisionResponse? Decision);

public sealed record ProposalDecisionsResponse(
    int ProposalId,
    string Title,
    string Status,
    int CurrentRound,
    int DurationMonths,
    decimal RequestedBudget,
    IReadOnlyList<DecisionRoundResponse> Rounds);
