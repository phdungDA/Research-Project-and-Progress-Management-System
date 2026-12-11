using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Rpms.Api.Authorization;
using Rpms.Application.Researchers;
using Rpms.Contracts.Common;
using Rpms.Contracts.Researchers;

namespace Rpms.Api.Controllers;

/// <summary>SRS 7.2 Researchers &amp; Reviewers: Researcher, PI, RO and Admin read; RO and Admin write.</summary>
[ApiController]
[Route("api/v1")]
[Produces("application/json")]
[ProducesResponseType<ProblemDetails>(StatusCodes.Status401Unauthorized)]
[ProducesResponseType<ProblemDetails>(StatusCodes.Status403Forbidden)]
public sealed class ResearchersController(IResearcherService researchers) : ControllerBase
{
    /// <summary>Lists researcher profiles; filter by unit, search by name or email.</summary>
    [HttpGet("researchers")]
    [Authorize(Policy = Policies.ViewResearchers)]
    [ProducesResponseType<PagedResult<ResearcherResponse>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> ListAsync([FromQuery] ResearcherListQuery query, CancellationToken ct) =>
        Ok(await researchers.ListAsync(query, ct));

    /// <summary>One researcher profile.</summary>
    [HttpGet("researchers/{id:int}")]
    [Authorize(Policy = Policies.ViewResearchers)]
    [ProducesResponseType<ResearcherResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> GetAsync(int id, CancellationToken ct) =>
        Ok(await researchers.GetAsync(id, ct));

    /// <summary>Creates a profile, optionally linked to an account. A duplicate email → 400.</summary>
    [HttpPost("researchers")]
    [Authorize(Policy = Policies.ManageResearchers)]
    [ProducesResponseType<ResearcherResponse>(StatusCodes.Status201Created)]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest)]
    public async Task<IActionResult> CreateAsync(ResearcherRequest request, CancellationToken ct)
    {
        var created = await researchers.CreateAsync(request, ct);
        return Created($"/api/v1/researchers/{created.ResearcherId}", created);
    }

    /// <summary>Replaces a researcher profile, including its link to an account.</summary>
    [HttpPut("researchers/{id:int}")]
    [Authorize(Policy = Policies.ManageResearchers)]
    [ProducesResponseType<ResearcherResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> UpdateAsync(int id, ResearcherRequest request, CancellationToken ct) =>
        Ok(await researchers.UpdateAsync(id, request, ct));

    /// <summary>Lists reviewers with their quota and open reviews.</summary>
    [HttpGet("reviewers")]
    [Authorize(Policy = Policies.ViewResearchers)]
    [ProducesResponseType<PagedResult<ReviewerResponse>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> ListReviewersAsync([FromQuery] ReviewerListQuery query, CancellationToken ct) =>
        Ok(await researchers.ListReviewersAsync(query, ct));

    /// <summary>Registers a researcher whose account holds ROLE_REV as a reviewer.</summary>
    [HttpPost("reviewers")]
    [Authorize(Policy = Policies.ManageResearchers)]
    [ProducesResponseType<ReviewerResponse>(StatusCodes.Status201Created)]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest)]
    public async Task<IActionResult> CreateReviewerAsync(CreateReviewerRequest request, CancellationToken ct)
    {
        var created = await researchers.CreateReviewerAsync(request, ct);
        return Created($"/api/v1/reviewers/{created.ReviewerId}", created);
    }
}
