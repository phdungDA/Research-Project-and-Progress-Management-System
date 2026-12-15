using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Rpms.Api.Authorization;
using Rpms.Application.Organisations;
using Rpms.Contracts.Common;
using Rpms.Contracts.Organisations;

namespace Rpms.Api.Controllers;

/// <summary>SRS 7.2 Organisations: every signed-in user reads; the Research Office and the Admin write.</summary>
[ApiController]
[Route("api/v1/organisations")]
[Produces("application/json")]
[ProducesResponseType<ProblemDetails>(StatusCodes.Status401Unauthorized)]
public sealed class OrganisationsController(IOrganisationService organisations) : ControllerBase
{
    /// <summary>Lists the units; filter by type, active flag or parent, search by code or name.</summary>
    [HttpGet]
    [Authorize]
    [ProducesResponseType<PagedResult<OrganisationResponse>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> ListAsync([FromQuery] OrganisationListQuery query, CancellationToken ct) =>
        Ok(await organisations.ListAsync(query, ct));

    /// <summary>Creates a unit. A duplicate code or an unknown parent → 400.</summary>
    [HttpPost]
    [Authorize(Policy = Policies.ManageOrganisations)]
    [ProducesResponseType<OrganisationResponse>(StatusCodes.Status201Created)]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status403Forbidden)]
    public async Task<IActionResult> CreateAsync(OrganisationRequest request, CancellationToken ct)
    {
        var created = await organisations.CreateAsync(request, ct);
        return Created($"/api/v1/organisations/{created.OrgId}", created);
    }

    /// <summary>Edits a unit; set isActive to false to retire it. It cannot be moved under its own sub-units.</summary>
    [HttpPut("{id:int}")]
    [Authorize(Policy = Policies.ManageOrganisations)]
    [ProducesResponseType<OrganisationResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status403Forbidden)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> UpdateAsync(int id, OrganisationRequest request, CancellationToken ct) =>
        Ok(await organisations.UpdateAsync(id, request, ct));
}
