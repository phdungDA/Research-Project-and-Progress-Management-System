using Rpms.Domain.Enums;

namespace Rpms.Infrastructure.Seed;

internal sealed record SeedMilestone(string Code, string Title, int TargetMonth, int CompletionPct = 0);

/// <summary>One of the 21 proposals of docs/seed-data.md. Reviewers are numbers of the reviewer accounts.</summary>
internal sealed record SeedProposal(
    int Number,
    string Title,
    ResearchField Field,
    string CallCode,
    string Pi,
    ProposalStatus Status,
    int DurationMonths,
    (BudgetCategory Category, decimal Amount)[] Budget,
    string[] Keywords,
    SeedMilestone[] Milestones,
    int[]? Reviewers = null,
    ProjectStatus? Project = null);

/// <summary>The fixed part of the Seed Data: everything a team member does not have to write.</summary>
internal static class SeedPlan
{
    public const string OldCallCode = "CALL-2025-01";

    private const string An = "an.nguyen";
    private const string Pi2 = "pi2";
    private const string Pi3 = "pi3";
    private const string C25 = OldCallCode;
    private const string C26 = DbInitializer.CallCode;
    private const string C26B = "CALL-2026-02";

    /// <summary>These proposals need no human-written value, so they are loaded with the master data.</summary>
    public static bool NeedsNoContent(SeedProposal p) => p.Status
        is ProposalStatus.Draft or ProposalStatus.Submitted or ProposalStatus.UnderReview or ProposalStatus.Cancelled;

    private static (BudgetCategory, decimal)[] Budget(
        decimal personnel, BudgetCategory second, decimal secondAmount, BudgetCategory third, decimal thirdAmount) =>
        [(BudgetCategory.Personnel, personnel), (second, secondAmount), (third, thirdAmount)];

    /// <summary>
    /// The plan of a 24-month project started 14 months before seeding: 2 milestones done, the third one overdue.
    /// </summary>
    private static SeedMilestone[] LongPlan() =>
    [
        new("M1", "Literature review and detailed design", 3, 100),
        new("M2", "Data collection", 9, 100),
        new("M3", "Analysis and prototype", 12, 60),
        new("M4", "Final report and publication", 24),
    ];

    private static SeedMilestone[] FinishedPlan() =>
    [
        new("M1", "Detailed design", 3, 100),
        new("M2", "Data collection and experiments", 6, 100),
        new("M3", "Analysis of the results", 9, 100),
        new("M4", "Final report", 12, 100),
    ];

    private static SeedMilestone[] ProposedPlan(int months) =>
    [
        new("M1", "Detailed design", months / 3),
        new("M2", "Experiments and data analysis", months * 2 / 3),
        new("M3", "Final report", months),
    ];

    public static IReadOnlyList<SeedProposal> Proposals { get; } =
    [
        new(1, "Deep learning for quality inspection of printed circuit boards", ResearchField.EngineeringTechnology,
            C26, An, ProposalStatus.Approved, 18,
            Budget(250_000_000m, BudgetCategory.Equipment, 150_000_000m, BudgetCategory.Publication, 50_000_000m),
            ["deep learning", "computer vision", "quality inspection"],
            [
                new("M1", "Image dataset collection and labelling", 1, 100),
                new("M2", "Model training and evaluation", 6, 40),
                new("M3", "Pilot deployment on one line", 12),
                new("M4", "Final report", 18),
            ],
            [1, 2], ProjectStatus.Active),
        // M1 is due after one month and has no progress, so the project always has an overdue milestone.
        new(2, "Low-cost sensor network for campus air quality monitoring", ResearchField.NaturalSciences,
            C26, An, ProposalStatus.Approved, 12,
            Budget(120_000_000m, BudgetCategory.Equipment, 130_000_000m, BudgetCategory.Materials, 50_000_000m),
            ["air quality", "sensor network", "internet of things"],
            [
                new("M1", "Sensor prototype", 1),
                new("M2", "Calibration against a reference station", 4),
                new("M3", "Campus deployment", 8),
                new("M4", "Data report", 12),
            ],
            [1, 2], ProjectStatus.Active),
        new(3, "Early screening of diabetic retinopathy from fundus images", ResearchField.MedicalHealthSciences,
            C25, Pi2, ProposalStatus.Approved, 24,
            Budget(220_000_000m, BudgetCategory.Equipment, 150_000_000m, BudgetCategory.Travel, 50_000_000m),
            ["diabetic retinopathy", "screening", "medical imaging"], LongPlan(), [2, 3], ProjectStatus.Active),
        new(4, "Solar-powered drip irrigation for dragon fruit farms", ResearchField.AgriculturalSciences,
            C25, Pi3, ProposalStatus.Approved, 24,
            Budget(160_000_000m, BudgetCategory.Equipment, 140_000_000m, BudgetCategory.Materials, 60_000_000m),
            ["drip irrigation", "solar power", "dragon fruit"], LongPlan(), [1, 4], ProjectStatus.Active),
        new(5, "Digital skills of small household businesses in the Mekong Delta", ResearchField.SocialSciences,
            C25, An, ProposalStatus.Approved, 24,
            Budget(150_000_000m, BudgetCategory.Travel, 60_000_000m, BudgetCategory.Other, 30_000_000m),
            ["digital skills", "household business", "survey"], LongPlan(), [1, 2], ProjectStatus.Active),
        new(6, "Digitising Han-Nom inscriptions of village communal houses", ResearchField.Humanities,
            C25, Pi2, ProposalStatus.Approved, 24,
            Budget(170_000_000m, BudgetCategory.Equipment, 70_000_000m, BudgetCategory.Publication, 30_000_000m),
            ["Han-Nom", "digitisation", "cultural heritage"], LongPlan(), [2, 3], ProjectStatus.Active),
        new(7, "Vibration-based fault diagnosis for induction motors", ResearchField.EngineeringTechnology,
            C25, Pi3, ProposalStatus.Approved, 12,
            Budget(180_000_000m, BudgetCategory.Equipment, 160_000_000m, BudgetCategory.Publication, 50_000_000m),
            ["fault diagnosis", "vibration analysis", "induction motor"], FinishedPlan(), [1, 4], ProjectStatus.Evaluated),
        new(8, "Adsorption of dyes from textile wastewater with rice husk biochar", ResearchField.NaturalSciences,
            C25, Pi2, ProposalStatus.Approved, 12,
            Budget(150_000_000m, BudgetCategory.Materials, 110_000_000m, BudgetCategory.Publication, 50_000_000m),
            ["biochar", "adsorption", "wastewater"], FinishedPlan(), [2, 3], ProjectStatus.Closed),
        new(9, "Commuting behaviour of students and the use of public transport", ResearchField.SocialSciences,
            C25, Pi3, ProposalStatus.Approved, 24,
            Budget(140_000_000m, BudgetCategory.Travel, 50_000_000m, BudgetCategory.Other, 30_000_000m),
            ["commuting", "public transport", "students"], LongPlan(), [1, 4], ProjectStatus.Cancelled),
        new(10, "Wearable monitoring of heart rate variability for shift workers", ResearchField.MedicalHealthSciences,
            C25, Pi2, ProposalStatus.Rejected, 18,
            Budget(180_000_000m, BudgetCategory.Equipment, 130_000_000m, BudgetCategory.Travel, 40_000_000m),
            ["wearable", "heart rate variability", "shift work"], ProposedPlan(18), [2, 3]),
        new(11, "Biological control of fall armyworm in maize", ResearchField.AgriculturalSciences,
            C25, Pi3, ProposalStatus.Rejected, 18,
            Budget(140_000_000m, BudgetCategory.Materials, 100_000_000m, BudgetCategory.Travel, 40_000_000m),
            ["fall armyworm", "biological control", "maize"], ProposedPlan(18), [1, 4]),
        new(12, "Oral histories of traditional craft villages", ResearchField.Humanities,
            C26, Pi2, ProposalStatus.RevisionRequired, 12,
            Budget(110_000_000m, BudgetCategory.Travel, 50_000_000m, BudgetCategory.Other, 20_000_000m),
            ["oral history", "craft village", "heritage"], ProposedPlan(12), [2, 3]),
        new(13, "Predictive maintenance of laboratory machines with edge computing", ResearchField.EngineeringTechnology,
            C26, An, ProposalStatus.UnderReview, 12,
            Budget(150_000_000m, BudgetCategory.Equipment, 120_000_000m, BudgetCategory.Publication, 30_000_000m),
            ["predictive maintenance", "edge computing", "sensors"], ProposedPlan(12), [1, 2]),
        new(14, "Water quality indicators of urban canals", ResearchField.NaturalSciences,
            C26B, Pi2, ProposalStatus.UnderReview, 18,
            Budget(130_000_000m, BudgetCategory.Materials, 90_000_000m, BudgetCategory.Travel, 30_000_000m),
            ["water quality", "urban canal", "monitoring"], ProposedPlan(18), [2, 3]),
        new(15, "Sleep quality and study results of university students", ResearchField.MedicalHealthSciences,
            C26B, Pi3, ProposalStatus.UnderReview, 12,
            Budget(100_000_000m, BudgetCategory.Equipment, 60_000_000m, BudgetCategory.Other, 20_000_000m),
            ["sleep quality", "students", "survey"], ProposedPlan(12), [1, 4]),
        new(16, "Recycling coffee grounds into soil conditioner", ResearchField.AgriculturalSciences,
            C26B, Pi2, ProposalStatus.Submitted, 12,
            Budget(100_000_000m, BudgetCategory.Materials, 80_000_000m, BudgetCategory.Publication, 20_000_000m),
            ["coffee grounds", "recycling", "soil"], ProposedPlan(12)),
        new(17, "Energy use of air conditioning in lecture halls", ResearchField.EngineeringTechnology,
            C26B, Pi3, ProposalStatus.Submitted, 12,
            Budget(120_000_000m, BudgetCategory.Equipment, 90_000_000m, BudgetCategory.Travel, 10_000_000m),
            ["energy use", "air conditioning", "lecture hall"], ProposedPlan(12)),
        new(18, "Chatbot for answering questions about academic regulations", ResearchField.EngineeringTechnology,
            C26, An, ProposalStatus.Draft, 9,
            Budget(90_000_000m, BudgetCategory.Equipment, 50_000_000m, BudgetCategory.Publication, 20_000_000m),
            ["chatbot", "retrieval", "regulations"], ProposedPlan(9)),
        new(19, "Reading culture among first-year students", ResearchField.Humanities,
            C26B, Pi2, ProposalStatus.Draft, 9,
            Budget(60_000_000m, BudgetCategory.Travel, 20_000_000m, BudgetCategory.Other, 10_000_000m),
            ["reading culture", "students", "library"], ProposedPlan(9)),
        new(20, "Part-time work and academic performance", ResearchField.SocialSciences,
            C26B, Pi3, ProposalStatus.Draft, 9,
            Budget(60_000_000m, BudgetCategory.Travel, 20_000_000m, BudgetCategory.Other, 10_000_000m),
            ["part-time work", "academic performance", "survey"], ProposedPlan(9)),
        new(21, "Microplastics in freshwater fish of local markets", ResearchField.NaturalSciences,
            C26B, An, ProposalStatus.Cancelled, 12,
            Budget(110_000_000m, BudgetCategory.Materials, 70_000_000m, BudgetCategory.Travel, 20_000_000m),
            ["microplastics", "freshwater fish", "food safety"], ProposedPlan(12)),
    ];
}
