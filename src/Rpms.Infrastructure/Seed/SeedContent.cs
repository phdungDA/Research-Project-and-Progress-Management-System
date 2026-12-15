using Rpms.Domain.Enums;

namespace Rpms.Infrastructure.Seed;

/// <summary>One review written by a team member: one score per criterion of the call, in order.</summary>
public sealed record SeedReview(IReadOnlyList<decimal>? Scores, string? Comments, Recommendation? Recommendation)
{
    public bool IsComplete => Scores is not null && !string.IsNullOrWhiteSpace(Comments) && Recommendation is not null;
}

/// <summary>The committee values of one decision, written by a team member. Only APPROVED has a budget.</summary>
public sealed record SeedDecision(decimal? ApprovedBudget, string? Rationale);

/// <summary>The 2 reviews and the decision of one review round.</summary>
public sealed record SeedRound(SeedReview FirstReview, SeedReview SecondReview, SeedDecision Decision);

/// <summary>The committee's final evaluation of a project, written by a team member.</summary>
public sealed record SeedEvaluation(decimal? Score, string? Comments);

/// <summary>
/// The human-written values of one seeded proposal: the round that led to its current status, the earlier round
/// when it was approved in round 2, and the final evaluation when its project is EVALUATED or CLOSED.
/// </summary>
public sealed record SeedProposalContent(SeedRound Final, SeedRound? Earlier = null, SeedEvaluation? Evaluation = null);

/// <summary>The human-written part of the Seed Data (SRS 10.2), keyed by the proposal number of docs/seed-data.md.</summary>
public sealed record SeedContent(IReadOnlyDictionary<int, SeedProposalContent> Proposals);
