using Rpms.Domain.Calls;
using Rpms.Domain.Enums;
using Rpms.Domain.Organisations;

namespace Rpms.Domain.Proposals;

/// <summary>Research proposal (SRS 5.1 #02). OrgId is the PI's unit.</summary>
public class Proposal
{
    public int ProposalId { get; set; }
    public int CallId { get; set; }
    public int OrgId { get; set; }
    public string Title { get; set; } = string.Empty;
    public ResearchField ResearchField { get; set; }
    public int DurationMonths { get; set; }
    public decimal RequestedBudget { get; set; }
    public ProposalStatus Status { get; set; } = ProposalStatus.Draft;
    public int RoundNo { get; set; } = 1;
    public DateTime? SubmittedAt { get; set; }
    public DateTime CreatedAt { get; set; }
    public DateTime UpdatedAt { get; set; }
    public byte[] RowVersion { get; set; } = [];

    public Call? Call { get; set; }
    public Organisation? Organisation { get; set; }
    public List<ProposalMember> Members { get; set; } = [];
    public List<ProposalKeyword> Keywords { get; set; } = [];
    public List<ProposalMilestone> Milestones { get; set; } = [];
    public List<ProposalBudgetItem> BudgetItems { get; set; } = [];
}
