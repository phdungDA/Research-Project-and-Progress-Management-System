using Rpms.Domain.Enums;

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
            FirstReview: new(Scores: [7, 8, 5], Comments: "Đề tài có sự chuẩn bị tốt, nội dung rõ ràng, tuy nhiên cần cải thiện thêm về mặt học thuật", Recommendation: Recommendation.Fund),
            SecondReview: new(Scores: [9, 6, 4], Comments: "Đề tài có sự chuẩn bị tốt về phần kỹ thuật, tính ứng dụng cần được làm rõ hơn, chi phí rõ ràng", Recommendation: Recommendation.Revise),
            Decision: new(ApprovedBudget: 413000000, Rationale: "Chi phí hợp lý")),

        // Project 2: "Low-cost sensor network for campus air quality monitoring", 12 months.
        SecondProject: new(
            FirstReview: new(Scores: [10, 9, 5], Comments: "Đề tài tốt, sẽ được ứng dụng trong tương lai, chi phí hợp lý ", Recommendation: Recommendation.Fund),
            SecondReview: new(Scores: [8, 7, 3], Comments: "Đề tài có sự chuẩn bị kĩ lưỡng, tuy nhiên cần xem lại về chi phí", Recommendation: Recommendation.Reject),
            Decision: new(ApprovedBudget: 270000000, Rationale: "Đề tài có tiềm năng ứng dụng cao")));
}
