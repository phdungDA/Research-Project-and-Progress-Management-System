using Rpms.Contracts.Common;
using Rpms.Contracts.Reviews;

namespace Rpms.Application.Reviews;

/// <summary>Reviewer assignment and peer review (SRS 7.2 Peer Review; BR-01, BR-07).</summary>
public interface IReviewService
{
    Task<IReadOnlyList<ReviewSummaryResponse>> AssignAsync(int proposalId, AssignReviewersRequest request, CancellationToken ct);

    Task<PagedResult<ReviewSummaryResponse>> ListAsync(ReviewListQuery query, CancellationToken ct);

    Task<ReviewDetailResponse> GetAsync(int reviewId, CancellationToken ct);

    Task<ReviewDetailResponse> AcceptAsync(int reviewId, CancellationToken ct);

    Task<ReviewDetailResponse> SaveScoresAsync(int reviewId, SaveScoresRequest request, CancellationToken ct);

    Task<ReviewDetailResponse> SubmitAsync(int reviewId, CancellationToken ct);

    Task<ReviewDetailResponse> DeclineAsync(int reviewId, DeclineReviewRequest request, CancellationToken ct);
}
