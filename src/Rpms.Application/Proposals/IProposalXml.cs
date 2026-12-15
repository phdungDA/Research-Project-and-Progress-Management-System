namespace Rpms.Application.Proposals;

/// <summary>Reads and writes proposal_metadata.xsd documents (SRS 7.3). Implemented in Infrastructure.</summary>
public interface IProposalXml
{
    /// <summary>
    /// Validates the document against the XSD and returns its content. Any problem (not well-formed, DTD, schema
    /// violation) throws <see cref="Common.XmlSchemaValidationException"/> listing every error with line and column.
    /// </summary>
    ProposalXmlData Read(Stream xml);

    /// <summary>Builds the document and validates it again with the same schema; an invalid result throws and is never returned.</summary>
    byte[] Write(ProposalXmlData data);
}

public sealed record ProposalXmlInvestigator(string FullName, string Email, string OrganisationCode);

public sealed record ProposalXmlItem(string Category, decimal Amount);

public sealed record ProposalXmlMilestone(string Code, string Title, int TargetMonth);

public sealed record ProposalXmlData(
    string CallCode,
    string Title,
    string Field,
    ProposalXmlInvestigator PrincipalInvestigator,
    IReadOnlyList<ProposalXmlInvestigator> CoInvestigators,
    int Duration,
    string Currency,
    decimal TotalAmount,
    IReadOnlyList<ProposalXmlItem> Items,
    IReadOnlyList<string> Keywords,
    IReadOnlyList<ProposalXmlMilestone> Milestones);

/// <summary>File returned by GET /proposals/{id}/export-xml.</summary>
public sealed record ProposalXmlFile(string FileName, byte[] Content);
