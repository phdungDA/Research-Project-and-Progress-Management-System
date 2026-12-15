using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Rpms.Api.Authorization;
using Rpms.Application.Expenses;
using Rpms.Contracts.Common;
using Rpms.Contracts.Expenses;
using Rpms.Domain;

namespace Rpms.Api.Controllers;

/// <summary>SRS 7.2 Expenses: members claim, the PI confirms, the Research Office approves (SCR-07).</summary>
[ApiController]
[Route("api/v1")]
[Produces("application/json")]
[ProducesResponseType<ProblemDetails>(StatusCodes.Status401Unauthorized)]
[ProducesResponseType<ProblemDetails>(StatusCodes.Status403Forbidden)]
[ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
public sealed class ExpensesController(IExpenseService expenses) : ControllerBase
{
    /// <summary>Lists the expenses of a project in the caller's scope.</summary>
    [HttpGet("projects/{id:int}/expenses")]
    [Authorize(Policy = Policies.ViewExpenses)]
    [ProducesResponseType<PagedResult<ExpenseResponse>>(StatusCodes.Status200OK)]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest)]
    public async Task<IActionResult> ListAsync(int id, [FromQuery] ExpenseListQuery query, CancellationToken ct) =>
        Ok(await expenses.ListAsync(id, query, ct));

    /// <summary>Claims an expense on a budget line of an ACTIVE project (BR-04, BR-10).</summary>
    [HttpPost("projects/{id:int}/expenses")]
    [Authorize(Policy = Policies.CreateExpense)]
    [ProducesResponseType<ExpenseResponse>(StatusCodes.Status201Created)]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status422UnprocessableEntity)]
    public async Task<IActionResult> CreateAsync(int id, CreateExpenseRequest request, CancellationToken ct)
    {
        var created = await expenses.CreateAsync(id, request, ct);
        return Created($"/api/v1/expenses/{created.ExpenseId}", created);
    }

    /// <summary>The PI confirms a member's expense: PENDING_PI → PENDING_RO.</summary>
    [HttpPatch("expenses/{id:int}/confirm")]
    [Authorize(Policy = Policies.ConfirmExpense)]
    [ProducesResponseType<ExpenseResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    public async Task<IActionResult> ConfirmAsync(int id, CancellationToken ct) =>
        Ok(await expenses.ConfirmAsync(id, ct));

    /// <summary>The Research Office approves: PENDING_RO → APPROVED within the budget line (BR-03, TC-13).</summary>
    [HttpPatch("expenses/{id:int}/approve")]
    [Authorize(Policy = Policies.ApproveExpense)]
    [ProducesResponseType<ExpenseResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status422UnprocessableEntity)]
    public async Task<IActionResult> ApproveAsync(int id, CancellationToken ct) =>
        Ok(await expenses.ApproveAsync(id, ct));

    /// <summary>
    /// Rejects with a reason. Two rows of the SRS 4.4 matrix share this endpoint (PI at PENDING_PI, Research
    /// Office at PENDING_RO), so it takes both roles and the service checks which one the status needs.
    /// </summary>
    [HttpPatch("expenses/{id:int}/reject")]
    [Authorize(Roles = Roles.PrincipalInvestigator + "," + Roles.ResearchOffice)]
    [ProducesResponseType<ExpenseResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    public async Task<IActionResult> RejectAsync(int id, RejectExpenseRequest request, CancellationToken ct) =>
        Ok(await expenses.RejectAsync(id, request, ct));
}
