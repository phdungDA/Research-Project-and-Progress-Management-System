using Rpms.Domain.Enums;
using Rpms.Domain.Proposals;

namespace Rpms.Domain.Decisions;

/// <summary>Committee decision, one per proposal round (SRS 5.1 #08).</summary>
public class Decision
{
    public int DecisionId { get; set; }
    public int ProposalId { get; set; }
    public int RoundNo { get; set; }
    public int CommitteeUserId { get; set; }
    public DecisionOutcome Outcome { get; set; }
    public decimal? ApprovedBudget { get; set; }
    public DateOnly? ProjectStartDate { get; set; }
    public string? Rationale { get; set; }
    public DateTime DecidedAt { get; set; }

    public Proposal? Proposal { get; set; }
}
