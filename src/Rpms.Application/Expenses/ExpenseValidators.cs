using FluentValidation;
using Rpms.Application.Common;
using Rpms.Contracts.Expenses;
using Rpms.Domain.Enums;

namespace Rpms.Application.Expenses;

public sealed class ExpenseListQueryValidator : ListQueryRules<ExpenseListQuery>
{
    private static readonly string[] SortFields = ["expensedate", "amount", "status", "category", "description"];

    public ExpenseListQueryValidator()
    {
        RuleFor(q => q.Status).Must(s => s is null || EnumText.TryParse<ExpenseStatus>(s, out _))
            .WithMessage("'Status' must be PENDING_PI, PENDING_RO, APPROVED or REJECTED.");
        RuleFor(q => q.Category).Must(c => c is null || EnumText.TryParse<BudgetCategory>(c, out _))
            .WithMessage("'Category' must be PERSONNEL, EQUIPMENT, MATERIALS, TRAVEL, PUBLICATION or OTHER.");
        RuleFor(q => q.To).Must((q, to) => to is null || q.From is null || to >= q.From)
            .WithMessage("'To' must not be before 'From'.");
        RuleFor(q => q.SortBy).Must(s => s is null || SortFields.Contains(s.ToLowerInvariant()))
            .WithMessage("'Sort By' must be one of: expenseDate, amount, status, category, description.");
    }
}

/// <summary>Format checks only. The date against the project dates is BR-04 and is checked by the service (422).</summary>
public sealed class CreateExpenseRequestValidator : AbstractValidator<CreateExpenseRequest>
{
    public CreateExpenseRequestValidator()
    {
        RuleFor(x => x.BudgetId).GreaterThan(0);
        RuleFor(x => x.Description).NotEmpty().MaximumLength(500);
        RuleFor(x => x.Amount).GreaterThan(0).PrecisionScale(18, 2, ignoreTrailingZeros: true);
        RuleFor(x => x.ExpenseDate).NotEqual(default(DateOnly)).WithMessage("'Expense Date' is required.");
        RuleFor(x => x.InvoiceRef).MaximumLength(100);
    }
}

public sealed class RejectExpenseRequestValidator : AbstractValidator<RejectExpenseRequest>
{
    public RejectExpenseRequestValidator()
    {
        RuleFor(x => x.Reason).NotEmpty().MaximumLength(1000);
    }
}
