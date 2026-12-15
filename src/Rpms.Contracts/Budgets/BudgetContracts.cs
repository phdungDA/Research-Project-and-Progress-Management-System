namespace Rpms.Contracts.Budgets;

/// <summary>
/// Body of PUT /api/v1/projects/{id}/budgets: the whole allocation. A category that is left out is allocated nothing.
/// </summary>
public sealed record UpdateBudgetsRequest(IReadOnlyList<BudgetLineRequest> Lines);

public sealed record BudgetLineRequest(string Category, decimal PlannedAmount);

/// <summary><c>SpentAmount</c> is the sum of the APPROVED expenses of the line.</summary>
public sealed record BudgetLineResponse(
    int BudgetId,
    string Category,
    decimal PlannedAmount,
    decimal SpentAmount,
    decimal RemainingAmount);

/// <summary>Response of GET and PUT /api/v1/projects/{id}/budgets: at most one line per category, so not paged.</summary>
public sealed record ProjectBudgetResponse(
    int ProjectId,
    decimal ApprovedBudget,
    decimal PlannedTotal,
    decimal SpentTotal,
    IReadOnlyList<BudgetLineResponse> Lines);
