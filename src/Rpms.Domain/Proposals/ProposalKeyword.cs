namespace Rpms.Domain.Proposals;

/// <summary>Proposal keyword (SRS 5.2), 3–10 per proposal as in the XSD.</summary>
public class ProposalKeyword
{
    public int ProposalId { get; set; }
    public string Keyword { get; set; } = string.Empty;

    public Proposal? Proposal { get; set; }
}
