using Rpms.Contracts.Common;
using Rpms.Contracts.Proposals;

namespace Rpms.Application.Proposals;

/// <summary>Proposals (SRS 7.2, 2.2, BR-02, BR-03, BR-04, SCR-03).</summary>
public interface IProposalService
{
    /// <summary>
    /// Only proposals in the caller's scope (SRS 4.4): RO and Admin all; Researcher/PI the ones they are a member of;
    /// Committee those of their calls; Reviewer the ones assigned to them after confirming no COI.
    /// </summary>
    Task<PagedResult<ProposalSummaryResponse>> ListAsync(ProposalListQuery query, CancellationToken ct);

    /// <summary>404 when missing; 403 ERR_FORBIDDEN_RESOURCE outside the caller's scope (TC-19).</summary>
    Task<ProposalDetailResponse> GetAsync(int proposalId, CancellationToken ct);

    /// <summary>Creates a DRAFT proposal in a PUBLISHED call.</summary>
    Task<ProposalDetailResponse> CreateAsync(CreateProposalRequest request, CancellationToken ct);

    /// <summary>
    /// Creates a DRAFT proposal from an XML file: XSD (400 with every error) → business checks (422/403/404/409) →
    /// one transaction. Nothing is written when anything fails (SRS 7.3, TC-15).
    /// </summary>
    Task<ProposalDetailResponse> ImportXmlAsync(Stream xml, CancellationToken ct);

    /// <summary>RO exports any proposal; Researcher and PI their own.</summary>
    Task<ProposalXmlFile> ExportXmlAsync(int proposalId, CancellationToken ct);

    /// <summary>A member edits the content while DRAFT or REVISION_REQUIRED.</summary>
    Task<ProposalDetailResponse> UpdateAsync(int proposalId, UpdateProposalRequest request, CancellationToken ct);

    /// <summary>The PI deletes a DRAFT.</summary>
    Task DeleteAsync(int proposalId, CancellationToken ct);

    /// <summary>The PI replaces the member list while DRAFT or REVISION_REQUIRED; the PI stays (BR-02).</summary>
    Task<ProposalDetailResponse> ReplaceMembersAsync(int proposalId, ReplaceMembersRequest request, CancellationToken ct);

    /// <summary>The PI submits (DRAFT) or resubmits (REVISION_REQUIRED, round + 1).</summary>
    Task<ProposalDetailResponse> SubmitAsync(int proposalId, CancellationToken ct);

    /// <summary>The PI withdraws a DRAFT or SUBMITTED proposal.</summary>
    Task<ProposalDetailResponse> CancelAsync(int proposalId, CancellationToken ct);
}
