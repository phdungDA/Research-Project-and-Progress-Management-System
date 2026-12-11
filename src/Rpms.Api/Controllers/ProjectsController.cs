using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Rpms.Api.Authorization;
using Rpms.Application.Projects;
using Rpms.Contracts.Common;
using Rpms.Contracts.Projects;

namespace Rpms.Api.Controllers;

/// <summary>SRS 7.2 Projects: list and detail (SCR-06), final evaluation (SCR-05), close and cancel.</summary>
[ApiController]
[Route("api/v1/projects")]
[Produces("application/json")]
[ProducesResponseType<ProblemDetails>(StatusCodes.Status401Unauthorized)]
[ProducesResponseType<ProblemDetails>(StatusCodes.Status403Forbidden)]
public sealed class ProjectsController(IProjectService projects) : ControllerBase
{
    /// <summary>Lists the projects in the caller's scope.</summary>
    [HttpGet]
    [Authorize(Policy = Policies.ViewProjects)]
    [ProducesResponseType<PagedResult<ProjectSummaryResponse>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> ListAsync([FromQuery] ProjectListQuery query, CancellationToken ct) =>
        Ok(await projects.ListAsync(query, ct));

    /// <summary>One project with its members. Outside the scope → 403 ERR_FORBIDDEN_RESOURCE.</summary>
    [HttpGet("{id:int}")]
    [Authorize(Policy = Policies.ViewProjects)]
    [ProducesResponseType<ProjectDetailResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> GetAsync(int id, CancellationToken ct) =>
        Ok(await projects.GetAsync(id, ct));

    /// <summary>Final evaluation: ACTIVE → EVALUATED (BR-05, BR-09, TC-14).</summary>
    [HttpPost("{id:int}/evaluation")]
    [Authorize(Policy = Policies.EvaluateProject)]
    [ProducesResponseType<FinalEvaluationResponse>(StatusCodes.Status201Created)]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status422UnprocessableEntity)]
    public async Task<IActionResult> EvaluateAsync(int id, FinalEvaluationRequest request, CancellationToken ct) =>
        Created($"/api/v1/projects/{id}", await projects.EvaluateAsync(id, request, ct));

    /// <summary>EVALUATED → CLOSED.</summary>
    [HttpPatch("{id:int}/close")]
    [Authorize(Policy = Policies.CloseProject)]
    [ProducesResponseType<ProjectDetailResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    public async Task<IActionResult> CloseAsync(int id, CancellationToken ct) =>
        Ok(await projects.CloseAsync(id, ct));

    /// <summary>ACTIVE → CANCELLED with a reason; PENDING_PI / PENDING_RO expenses are rejected.</summary>
    [HttpPatch("{id:int}/cancel")]
    [Authorize(Policy = Policies.CloseProject)]
    [ProducesResponseType<ProjectDetailResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    public async Task<IActionResult> CancelAsync(int id, CancelProjectRequest request, CancellationToken ct) =>
        Ok(await projects.CancelAsync(id, request, ct));
}
