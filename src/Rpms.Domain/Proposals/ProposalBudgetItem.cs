using Rpms.Domain.Enums;

namespace Rpms.Domain.Proposals;

/// <summary>Proposed budget item (SRS 5.2); items sum to RequestedBudget.</summary>
public class ProposalBudgetItem
{
    public int ProposalId { get; set; }
    public BudgetCategory Category { get; set; }
    public decimal Amount { get; set; }

    public Proposal? Proposal { get; set; }
}
