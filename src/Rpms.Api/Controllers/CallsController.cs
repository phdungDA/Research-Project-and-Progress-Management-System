using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Rpms.Api.Authorization;
using Rpms.Application.Calls;
using Rpms.Contracts.Calls;
using Rpms.Contracts.Common;

namespace Rpms.Api.Controllers;

/// <summary>SRS 7.2 Calls: the Research Office writes; Researcher, PI, Committee and Admin read within their scope (SRS 4.4, SCR-02).</summary>
[ApiController]
[Route("api/v1/calls")]
[Produces("application/json")]
[ProducesResponseType<ProblemDetails>(StatusCodes.Status401Unauthorized)]
[ProducesResponseType<ProblemDetails>(StatusCodes.Status403Forbidden)]
public sealed class CallsController(ICallService calls) : ControllerBase
{
    /// <summary>Lists the calls in the caller's scope; filter by status and fiscal year, search by code or title.</summary>
    [HttpGet]
    [Authorize(Policy = Policies.ViewCalls)]
    [ProducesResponseType<PagedResult<CallSummaryResponse>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> ListAsync([FromQuery] CallListQuery query, CancellationToken ct) =>
        Ok(await calls.ListAsync(query, ct));

    /// <summary>A call with its criteria and committee. Outside the caller's scope → 403 ERR_FORBIDDEN_RESOURCE.</summary>
    [HttpGet("{id:int}")]
    [Authorize(Policy = Policies.ViewCalls)]
    [ProducesResponseType<CallDetailResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> GetAsync(int id, CancellationToken ct) =>
        Ok(await calls.GetAsync(id, ct));

    /// <summary>Creates a DRAFT call. open_date must be before close_date (422 ERR_INVALID_DATE_RANGE).</summary>
    [HttpPost]
    [Authorize(Policy = Policies.ManageCalls)]
    [ProducesResponseType<CallDetailResponse>(StatusCodes.Status201Created)]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status422UnprocessableEntity)]
    public async Task<IActionResult> CreateAsync(CallRequest request, CancellationToken ct)
    {
        var created = await calls.CreateAsync(request, ct);
        return Created($"/api/v1/calls/{created.CallId}", created);
    }

    /// <summary>Edits a DRAFT call; any other status → 409 ERR_INVALID_STATE_TRANSITION.</summary>
    [HttpPut("{id:int}")]
    [Authorize(Policy = Policies.ManageCalls)]
    [ProducesResponseType<CallDetailResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status422UnprocessableEntity)]
    public async Task<IActionResult> UpdateAsync(int id, CallRequest request, CancellationToken ct) =>
        Ok(await calls.UpdateAsync(id, request, ct));

    /// <summary>Deletes a DRAFT call with its criteria and committee; a PUBLISHED or CLOSED call → 409 (TC-31).</summary>
    [HttpDelete("{id:int}")]
    [Authorize(Policy = Policies.ManageCalls)]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    public async Task<IActionResult> DeleteAsync(int id, CancellationToken ct)
    {
        await calls.DeleteAsync(id, ct);
        return NoContent();
    }

    /// <summary>Replaces the criteria of a DRAFT call. The weights are checked against 100% when publishing.</summary>
    [HttpPut("{id:int}/criteria")]
    [Authorize(Policy = Policies.ManageCalls)]
    [ProducesResponseType<CallDetailResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    public async Task<IActionResult> ReplaceCriteriaAsync(int id, ReplaceCriteriaRequest request, CancellationToken ct) =>
        Ok(await calls.ReplaceCriteriaAsync(id, request, ct));

    /// <summary>Replaces the committee while the call is DRAFT or PUBLISHED; every account must hold ROLE_COM.</summary>
    [HttpPut("{id:int}/committee")]
    [Authorize(Policy = Policies.ManageCalls)]
    [ProducesResponseType<CallDetailResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    public async Task<IActionResult> ReplaceCommitteeAsync(int id, ReplaceCommitteeRequest request, CancellationToken ct) =>
        Ok(await calls.ReplaceCommitteeAsync(id, request, ct));

    /// <summary>DRAFT → PUBLISHED. Weights must sum to exactly 100% (422 ERR_CRITERION_WEIGHT_SUM, TC-03).</summary>
    [HttpPatch("{id:int}/publish")]
    [Authorize(Policy = Policies.ManageCalls)]
    [ProducesResponseType<CallDetailResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status422UnprocessableEntity)]
    public async Task<IActionResult> PublishAsync(int id, CancellationToken ct) =>
        Ok(await calls.PublishAsync(id, ct));

    /// <summary>PUBLISHED → CLOSED (manual).</summary>
    [HttpPatch("{id:int}/close")]
    [Authorize(Policy = Policies.ManageCalls)]
    [ProducesResponseType<CallDetailResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    public async Task<IActionResult> CloseAsync(int id, CancellationToken ct) =>
        Ok(await calls.CloseAsync(id, ct));
}
