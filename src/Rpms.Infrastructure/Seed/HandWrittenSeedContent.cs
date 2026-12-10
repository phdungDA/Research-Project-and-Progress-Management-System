namespace Rpms.Infrastructure.Seed;

/// <summary>
/// ⚠ TEAM MEMBERS ONLY — never fill these values with AI (SRS 10.2, AGENTS.md section 14).
///
/// Until every null below is replaced, DbInitializer loads the accounts, units and the call but
/// skips the 2 ACTIVE projects.
///
/// Scores: one per criterion, in this order: Scientific merit (0–10), Feasibility (0–10), Budget (0–5).
/// Recommendation: Recommendation.Fund / Revise / Reject (add "using Rpms.Domain.Enums;").
/// ApprovedBudget (VND): more than 0 and at most the requested budget
/// (first project 450,000,000; second project 300,000,000).
/// </summary>
public static class HandWrittenSeedContent
{
    public static SeedContent Value { get; } = new(
        // Project 1: "Deep learning for quality inspection of printed circuit boards", 18 months.
        FirstProject: new(
            FirstReview: new(Scores: null, Comments: null, Recommendation: null),
            SecondReview: new(Scores: null, Comments: null, Recommendation: null),
            Decision: new(ApprovedBudget: null, Rationale: null)),

        // Project 2: "Low-cost sensor network for campus air quality monitoring", 12 months.
        SecondProject: new(
            FirstReview: new(Scores: null, Comments: null, Recommendation: null),
            SecondReview: new(Scores: null, Comments: null, Recommendation: null),
            Decision: new(ApprovedBudget: null, Rationale: null)));
}
