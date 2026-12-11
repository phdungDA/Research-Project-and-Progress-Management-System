using Rpms.Domain.Enums;

namespace Rpms.Infrastructure.Seed;

/// <summary>One review written by a team member: one score per criterion of the seeded call, in order.</summary>
public sealed record SeedReview(IReadOnlyList<decimal>? Scores, string? Comments, Recommendation? Recommendation)
{
    public bool IsComplete => Scores is not null && !string.IsNullOrWhiteSpace(Comments) && Recommendation is not null;
}

/// <summary>The committee values of one APPROVED decision, written by a team member.</summary>
public sealed record SeedDecision(decimal? ApprovedBudget, string? Rationale)
{
    public bool IsComplete => ApprovedBudget is not null && !string.IsNullOrWhiteSpace(Rationale);
}

public sealed record SeedProjectContent(SeedReview FirstReview, SeedReview SecondReview, SeedDecision Decision)
{
    public bool IsComplete => FirstReview.IsComplete && SecondReview.IsComplete && Decision.IsComplete;
}

/// <summary>The human-written part of the Seed Data (SRS 10.2).</summary>
public sealed record SeedContent(SeedProjectContent FirstProject, SeedProjectContent SecondProject)
{
    public bool IsComplete => FirstProject.IsComplete && SecondProject.IsComplete;
}
