using Rpms.Contracts.Common;
using Rpms.Contracts.Milestones;

namespace Rpms.Application.Milestones;

public interface IMilestoneService
{
    Task<PagedResult<MilestoneResponse>> ListAsync(int projectId, MilestoneListQuery query, CancellationToken ct);

    Task<MilestoneResponse> CreateAsync(int projectId, MilestoneRequest request, CancellationToken ct);

    Task<MilestoneResponse> UpdateAsync(int milestoneId, MilestoneRequest request, CancellationToken ct);

    Task DeleteAsync(int milestoneId, CancellationToken ct);

    Task<MilestoneResponse> UpdateProgressAsync(int milestoneId, MilestoneProgressRequest request, CancellationToken ct);
}
