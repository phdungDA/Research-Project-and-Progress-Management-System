using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Rpms.Api.Authorization;
using Rpms.Application.Budgets;
using Rpms.Contracts.Budgets;

namespace Rpms.Api.Controllers;

/// <summary>SRS 7.2 Budgets: the PI allocates the approved budget by category (SCR-07).</summary>
[ApiController]
[Route("api/v1/projects/{id:int}/budgets")]
[Produces("application/json")]
[ProducesResponseType<ProblemDetails>(StatusCodes.Status401Unauthorized)]
[ProducesResponseType<ProblemDetails>(StatusCodes.Status403Forbidden)]
[ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
public sealed class BudgetsController(IBudgetService budgets) : ControllerBase
{
    /// <summary>The budget lines of a project with the approved spending and what remains.</summary>
    [HttpGet]
    [Authorize(Policy = Policies.ViewExpenses)]
    [ProducesResponseType<ProjectBudgetResponse>(StatusCodes.Status200OK)]
    public async Task<IActionResult> GetAsync(int id, CancellationToken ct) =>
        Ok(await budgets.GetAsync(id, ct));

    /// <summary>
    /// Replaces the allocation of an ACTIVE project: the total stays within the approved budget and no line goes
    /// below its approved spending (BR-03, TC-27).
    /// </summary>
    [HttpPut]
    [Authorize(Policy = Policies.PlanProject)]
    [ProducesResponseType<ProjectBudgetResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status422UnprocessableEntity)]
    public async Task<IActionResult> UpdateAsync(int id, UpdateBudgetsRequest request, CancellationToken ct) =>
        Ok(await budgets.UpdateAsync(id, request, ct));
}
