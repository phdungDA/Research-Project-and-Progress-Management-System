using Rpms.Domain.Budgets;
using Rpms.Domain.Enums;

namespace Rpms.Domain.Expenses;

/// <summary>Expense against a budget line (SRS 5.1 #13); the project is reached through the budget.</summary>
public class Expense
{
    public int ExpenseId { get; set; }
    public int BudgetId { get; set; }
    public string Description { get; set; } = string.Empty;
    public decimal Amount { get; set; }
    public DateOnly ExpenseDate { get; set; }
    public string? InvoiceRef { get; set; }
    public ExpenseStatus Status { get; set; } = ExpenseStatus.PendingPi;
    public int CreatedBy { get; set; }
    public DateTime? PiConfirmedAt { get; set; }
    public int? ApprovedBy { get; set; }
    public DateTime? ApprovedAt { get; set; }
    public string? RejectReason { get; set; }
    public byte[] RowVersion { get; set; } = [];

    public Budget? Budget { get; set; }
}
