using Rpms.Contracts.Common;
using Rpms.Contracts.Expenses;

namespace Rpms.Application.Expenses;

public interface IExpenseService
{
    Task<PagedResult<ExpenseResponse>> ListAsync(int projectId, ExpenseListQuery query, CancellationToken ct);

    /// <summary>PENDING_RO when the PI of the project creates it, otherwise PENDING_PI (SRS 2.2).</summary>
    Task<ExpenseResponse> CreateAsync(int projectId, CreateExpenseRequest request, CancellationToken ct);

    /// <summary>PENDING_PI → PENDING_RO by the PI of the project.</summary>
    Task<ExpenseResponse> ConfirmAsync(int expenseId, CancellationToken ct);

    /// <summary>PENDING_RO → APPROVED by a Research Office user outside the project, within the budget line.</summary>
    Task<ExpenseResponse> ApproveAsync(int expenseId, CancellationToken ct);

    /// <summary>PENDING_PI → REJECTED by the PI, PENDING_RO → REJECTED by the Research Office.</summary>
    Task<ExpenseResponse> RejectAsync(int expenseId, RejectExpenseRequest request, CancellationToken ct);

    /// <summary>
    /// For the cancellation of a project (SRS 2.2): moves every PENDING_PI / PENDING_RO expense to REJECTED and
    /// records the history. It does not save: the caller holds the transaction and the write lock on the project
    /// row, and saves these rows together with the project.
    /// </summary>
    Task RejectPendingExpensesAsync(int projectId, string reason, CancellationToken ct);
}
