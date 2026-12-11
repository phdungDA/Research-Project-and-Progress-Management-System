using Rpms.Contracts.Common;
using Rpms.Contracts.Projects;

namespace Rpms.Application.Projects;

/// <summary>Project list and detail, within the caller's scope (SRS 4.4, 7.2 Projects).</summary>
public interface IProjectService
{
    Task<PagedResult<ProjectSummaryResponse>> ListAsync(ProjectListQuery query, CancellationToken ct);

    Task<ProjectDetailResponse> GetAsync(int projectId, CancellationToken ct);
}
