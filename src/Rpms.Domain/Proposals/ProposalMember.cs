using Rpms.Domain.Researchers;

namespace Rpms.Domain.Proposals;

/// <summary>Proposal member (SRS 5.2). At most one IsPi per proposal (filtered unique index, BR-02).</summary>
public class ProposalMember
{
    public int ProposalId { get; set; }
    public int ResearcherId { get; set; }
    public bool IsPi { get; set; }

    public Proposal? Proposal { get; set; }
    public Researcher? Researcher { get; set; }
}
