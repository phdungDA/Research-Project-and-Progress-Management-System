namespace Rpms.Domain.Enums;

/// <summary>Organisation type (SRS 5.1). FACULTY / INSTITUTE units are faculty roots for BR-01.</summary>
public enum OrgType
{
    Faculty,
    Institute,
    Lab,
    External,
}

/// <summary>Research field, same values as ResearchFieldType in proposal_metadata.xsd.</summary>
public enum ResearchField
{
    NaturalSciences,
    EngineeringTechnology,
    MedicalHealthSciences,
    AgriculturalSciences,
    SocialSciences,
    Humanities,
}

/// <summary>Budget category, same values as BudgetCategoryType in proposal_metadata.xsd.</summary>
public enum BudgetCategory
{
    Personnel,
    Equipment,
    Materials,
    Travel,
    Publication,
    Other,
}

/// <summary>Reason a Reviewer declines a review (SRS 5.1, Review.decline_reason).</summary>
public enum DeclineReason
{
    Coi,
    Other,
}

/// <summary>Reviewer recommendation (SRS 5.1, Review.recommendation).</summary>
public enum Recommendation
{
    Fund,
    Revise,
    Reject,
}

/// <summary>Committee decision outcome (SRS 5.1, Decision.outcome).</summary>
public enum DecisionOutcome
{
    Approved,
    RevisionRequired,
    Rejected,
}

/// <summary>Deliverable type (SRS 5.1).</summary>
public enum DeliverableType
{
    Report,
    Paper,
    Software,
    Dataset,
}

/// <summary>Final evaluation grade, computed from the score (SRS 5.2).</summary>
public enum EvaluationGrade
{
    Excellent,
    Good,
    Pass,
    Fail,
}

/// <summary>Entity types recorded in Workflow_Status_History (SRS 2.1, 7.2 GET /history).</summary>
public enum WorkflowEntityType
{
    Call,
    Proposal,
    Review,
    Project,
    Deliverable,
    Expense,
}
