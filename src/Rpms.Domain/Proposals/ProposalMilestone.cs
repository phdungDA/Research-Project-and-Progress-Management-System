namespace Rpms.Domain.Proposals;

/// <summary>Planned milestone in a proposal (SRS 5.2); copied to Milestone when the project is created.</summary>
public class ProposalMilestone
{
    public int ProposalId { get; set; }
    public string Code { get; set; } = string.Empty;
    public string Title { get; set; } = string.Empty;
    public int TargetMonth { get; set; }

    public Proposal? Proposal { get; set; }
}
