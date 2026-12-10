using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Rpms.Api.Authorization;
using Rpms.Application.Proposals;
using Rpms.Contracts.Common;
using Rpms.Contracts.Proposals;

namespace Rpms.Api.Controllers;

/// <summary>SRS 7.2 Proposals (SCR-03). The role policy is checked here; record-level rights are checked by the service.</summary>
[ApiController]
[Route("api/v1/proposals")]
[Produces("application/json")]
[ProducesResponseType<ProblemDetails>(StatusCodes.Status401Unauthorized)]
[ProducesResponseType<ProblemDetails>(StatusCodes.Status403Forbidden)]
public sealed class ProposalsController(IProposalService proposals) : ControllerBase
{
    /// <summary>Lists the proposals in the caller's scope.</summary>
    [HttpGet]
    [Authorize(Policy = Policies.ViewProposals)]
    [ProducesResponseType<PagedResult<ProposalSummaryResponse>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> ListAsync([FromQuery] ProposalListQuery query, CancellationToken ct) =>
        Ok(await proposals.ListAsync(query, ct));

    /// <summary>One proposal with members, keywords, milestone plan and budget. Outside the scope → 403 (TC-19).</summary>
    [HttpGet("{id:int}")]
    [Authorize(Policy = Policies.ViewProposals)]
    [ProducesResponseType<ProposalDetailResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> GetAsync(int id, CancellationToken ct) =>
        Ok(await proposals.GetAsync(id, ct));

    /// <summary>Creates a DRAFT proposal in a PUBLISHED call.</summary>
    [HttpPost]
    [Authorize(Policy = Policies.EditProposals)]
    [ProducesResponseType<ProposalDetailResponse>(StatusCodes.Status201Created)]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status422UnprocessableEntity)]
    public async Task<IActionResult> CreateAsync(CreateProposalRequest request, CancellationToken ct)
    {
        var created = await proposals.CreateAsync(request, ct);
        return Created($"/api/v1/proposals/{created.ProposalId}", created);
    }

    /// <summary>Replaces the content of a DRAFT or REVISION_REQUIRED proposal.</summary>
    [HttpPut("{id:int}")]
    [Authorize(Policy = Policies.EditProposals)]
    [ProducesResponseType<ProposalDetailResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    public async Task<IActionResult> UpdateAsync(int id, UpdateProposalRequest request, CancellationToken ct) =>
        Ok(await proposals.UpdateAsync(id, request, ct));

    /// <summary>The PI deletes a DRAFT; any other status → 409 (TC-31).</summary>
    [HttpDelete("{id:int}")]
    [Authorize(Policy = Policies.ManageProposalAsPi)]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    public async Task<IActionResult> DeleteAsync(int id, CancellationToken ct)
    {
        await proposals.DeleteAsync(id, ct);
        return NoContent();
    }

    /// <summary>The PI replaces the member list; the PI cannot be removed or doubled (BR-02).</summary>
    [HttpPut("{id:int}/members")]
    [Authorize(Policy = Policies.ManageProposalAsPi)]
    [ProducesResponseType<ProposalDetailResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status422UnprocessableEntity)]
    public async Task<IActionResult> ReplaceMembersAsync(int id, ReplaceMembersRequest request, CancellationToken ct) =>
        Ok(await proposals.ReplaceMembersAsync(id, request, ct));

    /// <summary>The PI submits or resubmits: BR-02, BR-03 and BR-04 (Vietnam time) are checked.</summary>
    [HttpPost("{id:int}/submit")]
    [Authorize(Policy = Policies.ManageProposalAsPi)]
    [ProducesResponseType<ProposalDetailResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status422UnprocessableEntity)]
    public async Task<IActionResult> SubmitAsync(int id, CancellationToken ct) =>
        Ok(await proposals.SubmitAsync(id, ct));

    /// <summary>The PI withdraws a DRAFT or SUBMITTED proposal.</summary>
    [HttpPost("{id:int}/cancel")]
    [Authorize(Policy = Policies.ManageProposalAsPi)]
    [ProducesResponseType<ProposalDetailResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    public async Task<IActionResult> CancelAsync(int id, CancellationToken ct) =>
        Ok(await proposals.CancelAsync(id, ct));
}
