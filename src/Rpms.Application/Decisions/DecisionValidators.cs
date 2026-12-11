using FluentValidation;
using Rpms.Application.Common;
using Rpms.Contracts.Decisions;
using Rpms.Domain.Enums;

namespace Rpms.Application.Decisions;

public sealed class DecisionRequestValidator : AbstractValidator<DecisionRequest>
{
    public DecisionRequestValidator()
    {
        RuleFor(x => x.Outcome).Cascade(CascadeMode.Stop).NotEmpty()
            .Must(v => EnumText.TryParse<DecisionOutcome>(v, out _))
            .WithMessage("'Outcome' must be APPROVED, REVISION_REQUIRED or REJECTED.");
        RuleFor(x => x.Rationale).MaximumLength(4000);

        When(x => IsApproval(x.Outcome), () =>
        {
            RuleFor(x => x.ApprovedBudget).Cascade(CascadeMode.Stop).NotNull().GreaterThan(0)
                .Must(v => decimal.Round(v!.Value, 2) == v.Value).WithMessage("'Approved Budget' has at most 2 decimal places.");
            // The range keeps the end date within the calendar; a start date in the past is allowed (TC-11).
            RuleFor(x => x.StartDate).Cascade(CascadeMode.Stop).NotNull()
                .Must(d => d!.Value.Year is >= 2000 and <= 2100).WithMessage("'Start Date' is out of range.");
        }).Otherwise(() =>
        {
            RuleFor(x => x.ApprovedBudget).Null().WithMessage("Only an APPROVED decision has an approved budget.");
            RuleFor(x => x.StartDate).Null().WithMessage("Only an APPROVED decision has a start date.");
        });
    }

    private static bool IsApproval(string? outcome) =>
        EnumText.TryParse<DecisionOutcome>(outcome, out var value) && value == DecisionOutcome.Approved;
}
