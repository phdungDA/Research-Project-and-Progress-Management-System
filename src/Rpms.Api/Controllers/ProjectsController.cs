using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Rpms.Api.Authorization;
using Rpms.Application.Projects;
using Rpms.Contracts.Common;
using Rpms.Contracts.Projects;

namespace Rpms.Api.Controllers;

/// <summary>SRS 7.2 Projects: list and detail within the caller's scope (SCR-06).</summary>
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
}
