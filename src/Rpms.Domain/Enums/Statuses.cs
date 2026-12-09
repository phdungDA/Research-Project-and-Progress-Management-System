namespace Rpms.Domain.Enums;

// Stored in the database and serialised in JSON as upper snake case strings
// (for example UnderReview -> "UNDER_REVIEW"), matching the names in SRS 2.2.

/// <summary>Call status (SRS 2.2).</summary>
public enum CallStatus
{
    Draft,
    Published,
    Closed,
}

/// <summary>Proposal status (SRS 2.2).</summary>
public enum ProposalStatus
{
    Draft,
    Submitted,
    UnderReview,
    RevisionRequired,
    Approved,
    Rejected,
    Cancelled,
}

/// <summary>Review status (SRS 2.2).</summary>
public enum ReviewStatus
{
    Assigned,
    Submitted,
    Declined,
}

/// <summary>Project status (SRS 2.2).</summary>
public enum ProjectStatus
{
    Active,
    Evaluated,
    Closed,
    Cancelled,
}

/// <summary>Milestone status (SRS 2.2). "Overdue" is computed, never stored.</summary>
public enum MilestoneStatus
{
    Planned,
    InProgress,
    Completed,
}

/// <summary>Deliverable status (SRS 2.2).</summary>
public enum DeliverableStatus
{
    Submitted,
    Verified,
    Rejected,
}

/// <summary>Expense status (SRS 2.2).</summary>
public enum ExpenseStatus
{
    PendingPi,
    PendingRo,
    Approved,
    Rejected,
}
