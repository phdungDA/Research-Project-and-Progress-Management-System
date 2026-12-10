using Rpms.Contracts.Common;
using Rpms.Contracts.Researchers;

namespace Rpms.Application.Researchers;

/// <summary>Researcher profiles and reviewer registration (SRS 7.2 Researchers &amp; Reviewers).</summary>
public interface IResearcherService
{
    Task<PagedResult<ResearcherResponse>> ListAsync(ResearcherListQuery query, CancellationToken ct);

    Task<ResearcherResponse> GetAsync(int researcherId, CancellationToken ct);

    Task<ResearcherResponse> CreateAsync(ResearcherRequest request, CancellationToken ct);

    Task<ResearcherResponse> UpdateAsync(int researcherId, ResearcherRequest request, CancellationToken ct);

    Task<PagedResult<ReviewerResponse>> ListReviewersAsync(ReviewerListQuery query, CancellationToken ct);

    Task<ReviewerResponse> CreateReviewerAsync(CreateReviewerRequest request, CancellationToken ct);
}
