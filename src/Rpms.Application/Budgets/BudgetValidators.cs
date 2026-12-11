using FluentValidation;
using Rpms.Application.Common;
using Rpms.Contracts.Budgets;
using Rpms.Domain.Enums;

namespace Rpms.Application.Budgets;

/// <summary>Format checks only. The totals against the approved budget and the spending are BR-03 (422).</summary>
public sealed class UpdateBudgetsRequestValidator : AbstractValidator<UpdateBudgetsRequest>
{
    public UpdateBudgetsRequestValidator()
    {
        RuleFor(x => x.Lines).Cascade(CascadeMode.Stop)
            .NotEmpty()
            .Must(lines => lines.All(l => l is not null && IsCategory(l.Category)))
            .WithMessage("Each category must be PERSONNEL, EQUIPMENT, MATERIALS, TRAVEL, PUBLICATION or OTHER.")
            .Must(lines => lines.Select(l => l.Category.ToUpperInvariant()).Distinct().Count() == lines.Count)
            .WithMessage("A category can appear only once.");
        RuleForEach(x => x.Lines).ChildRules(line => line
                .RuleFor(l => l.PlannedAmount).GreaterThanOrEqualTo(0).PrecisionScale(18, 2, ignoreTrailingZeros: true))
            .When(x => x.Lines is not null && x.Lines.All(l => l is not null));
    }

    // Exact names only (any case): BudgetService reads them with Enum.Parse and the duplicate check compares the text,
    // so the looser spellings EnumText accepts ("TRA_VEL", " travel ") must not get through.
    private static bool IsCategory(string? text) =>
        EnumText.TryParse<BudgetCategory>(text, out var category)
        && string.Equals(EnumText.ToApi(category), text, StringComparison.OrdinalIgnoreCase);
}
