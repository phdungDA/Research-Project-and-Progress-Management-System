using Rpms.Contracts.Common;
using Rpms.Contracts.Projects;

namespace Rpms.Application.Projects;

/// <summary>Projects: list and detail within the caller's scope, final evaluation, close and cancel (SRS 4.4, 7.2).</summary>
public interface IProjectService
{
    Task<PagedResult<ProjectSummaryResponse>> ListAsync(ProjectListQuery query, CancellationToken ct);

    Task<ProjectDetailResponse> GetAsync(int projectId, CancellationToken ct);

    /// <summary>ACTIVE → EVALUATED (BR-05, BR-09).</summary>
    Task<FinalEvaluationResponse> EvaluateAsync(int projectId, FinalEvaluationRequest request, CancellationToken ct);

    /// <summary>EVALUATED → CLOSED.</summary>
    Task<ProjectDetailResponse> CloseAsync(int projectId, CancellationToken ct);

    /// <summary>ACTIVE → CANCELLED; the pending expenses are rejected.</summary>
    Task<ProjectDetailResponse> CancelAsync(int projectId, CancelProjectRequest request, CancellationToken ct);
}
