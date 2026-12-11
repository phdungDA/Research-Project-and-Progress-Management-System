using Rpms.Contracts.Common;

namespace Rpms.Contracts.Expenses;

/// <summary>Query of GET /api/v1/projects/{id}/expenses; search matches the description or invoice reference.</summary>
public class ExpenseListQuery : ListQuery
{
    /// <summary>PENDING_PI, PENDING_RO, APPROVED or REJECTED.</summary>
    public string? Status { get; set; }

    /// <summary>Category of the budget line.</summary>
    public string? Category { get; set; }

    /// <summary>First expense date included.</summary>
    public DateOnly? From { get; set; }

    /// <summary>Last expense date included.</summary>
    public DateOnly? To { get; set; }
}

/// <summary>Body of POST /api/v1/projects/{id}/expenses.</summary>
public sealed record CreateExpenseRequest(
    int BudgetId,
    string Description,
    decimal Amount,
    DateOnly ExpenseDate,
    string? InvoiceRef);

/// <summary>Body of PATCH /api/v1/expenses/{id}/reject.</summary>
public sealed record RejectExpenseRequest(string Reason);

public sealed record ExpenseResponse(
    int ExpenseId,
    int ProjectId,
    int BudgetId,
    string Category,
    string Description,
    decimal Amount,
    DateOnly ExpenseDate,
    string? InvoiceRef,
    string Status,
    int CreatedBy,
    string? CreatedByName,
    DateTime? PiConfirmedAt,
    int? ApprovedBy,
    DateTime? ApprovedAt,
    string? RejectReason);
