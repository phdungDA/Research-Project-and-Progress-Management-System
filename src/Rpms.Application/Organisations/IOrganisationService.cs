using Rpms.Contracts.Common;
using Rpms.Contracts.Organisations;

namespace Rpms.Application.Organisations;

/// <summary>Unit tree master data (SRS 7.2 Organisations).</summary>
public interface IOrganisationService
{
    Task<PagedResult<OrganisationResponse>> ListAsync(OrganisationListQuery query, CancellationToken ct);

    Task<OrganisationResponse> CreateAsync(OrganisationRequest request, CancellationToken ct);

    Task<OrganisationResponse> UpdateAsync(int orgId, OrganisationRequest request, CancellationToken ct);
}
