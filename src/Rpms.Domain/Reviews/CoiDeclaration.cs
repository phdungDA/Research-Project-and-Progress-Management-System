using Rpms.Domain.Proposals;
using Rpms.Domain.Researchers;

namespace Rpms.Domain.Reviews;

/// <summary>Conflict-of-interest declaration (SRS 5.2), created when a review is declined with reason COI.</summary>
public class CoiDeclaration
{
    public int CoiId { get; set; }
    public int ReviewerId { get; set; }
    public int ProposalId { get; set; }
    public string? Reason { get; set; }
    public DateTime DeclaredAt { get; set; }

    public Reviewer? Reviewer { get; set; }
    public Proposal? Proposal { get; set; }
}
