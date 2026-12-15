using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Rpms.Api.Authorization;
using Rpms.Application.Reviews;
using Rpms.Contracts.Common;
using Rpms.Contracts.Reviews;

namespace Rpms.Api.Controllers;

/// <summary>SRS 7.2 Peer Review (SCR-04). The role policy is checked here; record-level rights by the service.</summary>
[ApiController]
[Route("api/v1")]
[Produces("application/json")]
[ProducesResponseType<ProblemDetails>(StatusCodes.Status401Unauthorized)]
[ProducesResponseType<ProblemDetails>(StatusCodes.Status403Forbidden)]
public sealed class ReviewsController(IReviewService reviews) : ControllerBase
{
    /// <summary>Assigns reviewers (BR-01, BR-07); the first assignment moves the proposal to UNDER_REVIEW.</summary>
    [HttpPost("proposals/{proposalId:int}/reviewers")]
    [Authorize(Policy = Policies.AssignReviewers)]
    [ProducesResponseType<IReadOnlyList<ReviewSummaryResponse>>(StatusCodes.Status201Created)]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status422UnprocessableEntity)]
    public async Task<IActionResult> AssignAsync(int proposalId, AssignReviewersRequest request, CancellationToken ct) =>
        Created($"/api/v1/reviews?proposalId={proposalId}", await reviews.AssignAsync(proposalId, request, ct));

    /// <summary>The reviews in the caller's scope (a Reviewer: their own).</summary>
    [HttpGet("reviews")]
    [Authorize(Policy = Policies.ViewReviews)]
    [ProducesResponseType<PagedResult<ReviewSummaryResponse>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> ListAsync([FromQuery] ReviewListQuery query, CancellationToken ct) =>
        Ok(await reviews.ListAsync(query, ct));

    /// <summary>One review with the criteria of the call. Another reviewer's review → 403 (TC-20).</summary>
    [HttpGet("reviews/{id:int}")]
    [Authorize(Policy = Policies.ViewReviews)]
    [ProducesResponseType<ReviewDetailResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> GetAsync(int id, CancellationToken ct) =>
        Ok(await reviews.GetAsync(id, ct));

    /// <summary>The reviewer confirms having no conflict of interest.</summary>
    [HttpPost("reviews/{id:int}/accept")]
    [Authorize(Policy = Policies.SubmitReviews)]
    [ProducesResponseType<ReviewDetailResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    public async Task<IActionResult> AcceptAsync(int id, CancellationToken ct) =>
        Ok(await reviews.AcceptAsync(id, ct));

    /// <summary>Saves a draft; before confirming no COI → 409 ERR_COI_NOT_CONFIRMED (TC-25).</summary>
    [HttpPut("reviews/{id:int}/scores")]
    [Authorize(Policy = Policies.SubmitReviews)]
    [ProducesResponseType<ReviewDetailResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    public async Task<IActionResult> SaveScoresAsync(int id, SaveScoresRequest request, CancellationToken ct) =>
        Ok(await reviews.SaveScoresAsync(id, request, ct));

    /// <summary>Submits the saved draft and computes total_score (SRS 6.3).</summary>
    [HttpPost("reviews/{id:int}/submit")]
    [Authorize(Policy = Policies.SubmitReviews)]
    [ProducesResponseType<ReviewDetailResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    public async Task<IActionResult> SubmitAsync(int id, CancellationToken ct) =>
        Ok(await reviews.SubmitAsync(id, ct));

    /// <summary>Declines the review; reason COI also records a COI_Declaration.</summary>
    [HttpPost("reviews/{id:int}/decline")]
    [Authorize(Policy = Policies.SubmitReviews)]
    [ProducesResponseType<ReviewDetailResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    public async Task<IActionResult> DeclineAsync(int id, DeclineReviewRequest request, CancellationToken ct) =>
        Ok(await reviews.DeclineAsync(id, request, ct));
}
