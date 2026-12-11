using Rpms.Domain.Enums;

namespace Rpms.Infrastructure.Seed;

/// <summary>
/// ⚠ TEAM MEMBERS ONLY — never fill these values with AI (SRS 10.2, AGENTS.md section 14).
///
/// A proposal below is loaded only when every one of its values is written; the others are skipped with a warning.
/// Fill them in and restart the API: the proposals that are now complete are added.
///
/// Scores: one per criterion, in this order: Scientific merit (0–10), Feasibility (0–10), Budget (0–5),
/// written as a list of 3 numbers. Recommendation: Recommendation.Fund / Revise / Reject (add "using Rpms.Domain.Enums;").
/// ApprovedBudget (VND, APPROVED proposals only): more than 0 and at most the requested budget; otherwise leave null.
/// Evaluation score: 0–100.
/// </summary>
public static class HandWrittenSeedContent
{
    public static SeedContent Value { get; } = new(new Dictionary<int, SeedProposalContent>
    {
        // 1. APPROVED, ACTIVE project (CALL-2026-01): "Deep learning for quality inspection of printed circuit boards",
        // 18 months, requested 450,000,000.
        [1] = new(Final: new(
            FirstReview: new(Scores: [7, 8, 5], Comments: "Đề tài có sự chuẩn bị tốt, nội dung rõ ràng, tuy nhiên cần cải thiện thêm về mặt học thuật", Recommendation: Recommendation.Fund),
            SecondReview: new(Scores: [9, 6, 4], Comments: "Đề tài có sự chuẩn bị tốt về phần kỹ thuật, tính ứng dụng cần được làm rõ hơn, chi phí rõ ràng", Recommendation: Recommendation.Revise),
            Decision: new(ApprovedBudget: 413000000, Rationale: "Chi phí hợp lý"))),

        // 2. APPROVED, ACTIVE project (CALL-2026-01): "Low-cost sensor network for campus air quality monitoring",
        // 12 months, requested 300,000,000.
        [2] = new(Final: new(
            FirstReview: new(Scores: [10, 9, 5], Comments: "Đề tài tốt, sẽ được ứng dụng trong tương lai, chi phí hợp lý ", Recommendation: Recommendation.Fund),
            SecondReview: new(Scores: [8, 7, 3], Comments: "Đề tài có sự chuẩn bị kĩ lưỡng, tuy nhiên cần xem lại về chi phí", Recommendation: Recommendation.Reject),
            Decision: new(ApprovedBudget: 270000000, Rationale: "Đề tài có tiềm năng ứng dụng cao"))),

        // 3. APPROVED, ACTIVE project: "Early screening of diabetic retinopathy from fundus images",
        // 24 months, requested 420,000,000.
        [3] = new(Final: new(
            FirstReview: new(Scores: null, Comments: null, Recommendation: null),
            SecondReview: new(Scores: null, Comments: null, Recommendation: null),
            Decision: new(ApprovedBudget: null, Rationale: null))),

        // 4. APPROVED, ACTIVE project: "Solar-powered drip irrigation for dragon fruit farms",
        // 24 months, requested 360,000,000.
        [4] = new(Final: new(
            FirstReview: new(Scores: null, Comments: null, Recommendation: null),
            SecondReview: new(Scores: null, Comments: null, Recommendation: null),
            Decision: new(ApprovedBudget: null, Rationale: null))),

        // 5. APPROVED in round 2, ACTIVE project: "Digital skills of small household businesses in the Mekong Delta",
        // 24 months, requested 240,000,000. "Earlier" is round 1, which ended with REVISION_REQUIRED.
        [5] = new(
            Final: new(
                FirstReview: new(Scores: null, Comments: null, Recommendation: null),
                SecondReview: new(Scores: null, Comments: null, Recommendation: null),
                Decision: new(ApprovedBudget: null, Rationale: null)),
            Earlier: new(
                FirstReview: new(Scores: null, Comments: null, Recommendation: null),
                SecondReview: new(Scores: null, Comments: null, Recommendation: null),
                Decision: new(ApprovedBudget: null, Rationale: null))),

        // 6. APPROVED, ACTIVE project: "Digitising Han-Nom inscriptions of village communal houses",
        // 24 months, requested 270,000,000.
        [6] = new(Final: new(
            FirstReview: new(Scores: null, Comments: null, Recommendation: null),
            SecondReview: new(Scores: null, Comments: null, Recommendation: null),
            Decision: new(ApprovedBudget: null, Rationale: null))),

        // 7. APPROVED, EVALUATED project: "Vibration-based fault diagnosis for induction motors",
        // 12 months, requested 390,000,000.
        [7] = new(
            Final: new(
                FirstReview: new(Scores: null, Comments: null, Recommendation: null),
                SecondReview: new(Scores: null, Comments: null, Recommendation: null),
                Decision: new(ApprovedBudget: null, Rationale: null)),
            Evaluation: new(Score: null, Comments: null)),

        // 8. APPROVED, CLOSED project: "Adsorption of dyes from textile wastewater with rice husk biochar",
        // 12 months, requested 310,000,000.
        [8] = new(
            Final: new(
                FirstReview: new(Scores: null, Comments: null, Recommendation: null),
                SecondReview: new(Scores: null, Comments: null, Recommendation: null),
                Decision: new(ApprovedBudget: null, Rationale: null)),
            Evaluation: new(Score: null, Comments: null)),

        // 9. APPROVED, CANCELLED project: "Commuting behaviour of students and the use of public transport",
        // 24 months, requested 220,000,000.
        [9] = new(Final: new(
            FirstReview: new(Scores: null, Comments: null, Recommendation: null),
            SecondReview: new(Scores: null, Comments: null, Recommendation: null),
            Decision: new(ApprovedBudget: null, Rationale: null))),

        // 10. REJECTED: "Wearable monitoring of heart rate variability for shift workers",
        // 18 months, requested 350,000,000.
        [10] = new(Final: new(
            FirstReview: new(Scores: null, Comments: null, Recommendation: null),
            SecondReview: new(Scores: null, Comments: null, Recommendation: null),
            Decision: new(ApprovedBudget: null, Rationale: null))),

        // 11. REJECTED: "Biological control of fall armyworm in maize", 18 months, requested 280,000,000.
        [11] = new(Final: new(
            FirstReview: new(Scores: null, Comments: null, Recommendation: null),
            SecondReview: new(Scores: null, Comments: null, Recommendation: null),
            Decision: new(ApprovedBudget: null, Rationale: null))),

        // 12. REVISION_REQUIRED: "Oral histories of traditional craft villages", 12 months, requested 180,000,000.
        [12] = new(Final: new(
            FirstReview: new(Scores: null, Comments: null, Recommendation: null),
            SecondReview: new(Scores: null, Comments: null, Recommendation: null),
            Decision: new(ApprovedBudget: null, Rationale: null))),
    });
}
