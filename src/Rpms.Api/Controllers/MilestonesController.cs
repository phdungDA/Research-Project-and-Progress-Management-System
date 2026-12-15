using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Rpms.Api.Authorization;
using Rpms.Application.Milestones;
using Rpms.Contracts.Common;
using Rpms.Contracts.Milestones;

namespace Rpms.Api.Controllers;

/// <summary>SRS 7.2 Milestones: the PI plans, project members update the progress (SCR-06).</summary>
[ApiController]
[Route("api/v1")]
[Produces("application/json")]
[ProducesResponseType<ProblemDetails>(StatusCodes.Status401Unauthorized)]
[ProducesResponseType<ProblemDetails>(StatusCodes.Status403Forbidden)]
[ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
public sealed class MilestonesController(IMilestoneService milestones) : ControllerBase
{
    /// <summary>Lists the milestones of a project in the caller's scope.</summary>
    [HttpGet("projects/{id:int}/milestones")]
    [Authorize(Policy = Policies.ViewProjects)]
    [ProducesResponseType<PagedResult<MilestoneResponse>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> ListAsync(int id, [FromQuery] MilestoneListQuery query, CancellationToken ct) =>
        Ok(await milestones.ListAsync(id, query, ct));

    /// <summary>Adds a PLANNED milestone; the due date lies within the project dates (BR-04).</summary>
    [HttpPost("projects/{id:int}/milestones")]
    [Authorize(Policy = Policies.PlanProject)]
    [ProducesResponseType<MilestoneResponse>(StatusCodes.Status201Created)]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status422UnprocessableEntity)]
    public async Task<IActionResult> CreateAsync(int id, MilestoneRequest request, CancellationToken ct)
    {
        var created = await milestones.CreateAsync(id, request, ct);
        return Created($"/api/v1/milestones/{created.MilestoneId}", created);
    }

    /// <summary>Edits code, title and due date; the due date of a COMPLETED milestone is locked (409).</summary>
    [HttpPut("milestones/{id:int}")]
    [Authorize(Policy = Policies.PlanProject)]
    [ProducesResponseType<MilestoneResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status422UnprocessableEntity)]
    public async Task<IActionResult> UpdateAsync(int id, MilestoneRequest request, CancellationToken ct) =>
        Ok(await milestones.UpdateAsync(id, request, ct));

    /// <summary>Deletes a milestone that is not COMPLETED and has no deliverable (409 otherwise).</summary>
    [HttpDelete("milestones/{id:int}")]
    [Authorize(Policy = Policies.PlanProject)]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    public async Task<IActionResult> DeleteAsync(int id, CancellationToken ct)
    {
        await milestones.DeleteAsync(id, ct);
        return NoContent();
    }

    /// <summary>Sets the completion percentage: above 0 → IN_PROGRESS, 100 → COMPLETED (SRS 2.2, TC-32).</summary>
    [HttpPatch("milestones/{id:int}/progress")]
    [Authorize(Policy = Policies.UpdateProgress)]
    [ProducesResponseType<MilestoneResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    public async Task<IActionResult> UpdateProgressAsync(int id, MilestoneProgressRequest request, CancellationToken ct) =>
        Ok(await milestones.UpdateProgressAsync(id, request, ct));
}
