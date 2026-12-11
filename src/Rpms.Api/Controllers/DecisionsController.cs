using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Rpms.Api.Authorization;
using Rpms.Application.Decisions;
using Rpms.Contracts.Decisions;

namespace Rpms.Api.Controllers;

/// <summary>SRS 7.2 Decisions (SCR-05): the committee writes; RO, PI and Admin read.</summary>
[ApiController]
[Route("api/v1/proposals/{proposalId:int}/decisions")]
[Produces("application/json")]
[ProducesResponseType<ProblemDetails>(StatusCodes.Status401Unauthorized)]
[ProducesResponseType<ProblemDetails>(StatusCodes.Status403Forbidden)]
public sealed class DecisionsController(IDecisionService decisions) : ControllerBase
{
    /// <summary>Scores per review, the round average and the decision of each round, within the caller's scope.</summary>
    [HttpGet]
    // Every role may open a proposal; the service narrows this to the committee, RO, PI and Admin.
    [Authorize(Policy = Policies.ViewProposals)]
    [ProducesResponseType<ProposalDecisionsResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> GetAsync(int proposalId, CancellationToken ct) =>
        Ok(await decisions.GetAsync(proposalId, ct));

    /// <summary>Decides the current round (BR-05, BR-08); APPROVED creates the project (BR-03).</summary>
    [HttpPost]
    [Authorize(Policy = Policies.IssueDecisions)]
    [ProducesResponseType<DecisionResponse>(StatusCodes.Status201Created)]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status422UnprocessableEntity)]
    public async Task<IActionResult> CreateAsync(int proposalId, DecisionRequest request, CancellationToken ct) =>
        Created($"/api/v1/proposals/{proposalId}/decisions", await decisions.CreateAsync(proposalId, request, ct));
}
