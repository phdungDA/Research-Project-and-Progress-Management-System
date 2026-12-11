using FluentValidation;
using Rpms.Application.Common;
using Rpms.Contracts.History;
using Rpms.Domain.Enums;

namespace Rpms.Application.History;

public sealed class HistoryQueryValidator : ListQueryRules<HistoryQuery>
{
    public HistoryQueryValidator()
    {
        RuleFor(q => q.EntityType)
            .Must(s => EnumText.TryParse<WorkflowEntityType>(s, out _))
            .WithMessage("'Entity Type' must be CALL, PROPOSAL, REVIEW, PROJECT, DELIVERABLE or EXPENSE.");
        RuleFor(q => q.EntityId).NotNull().GreaterThan(0);
        RuleFor(q => q.SortBy)
            .Must(s => s is null || s.Equals("changedAt", StringComparison.OrdinalIgnoreCase))
            .WithMessage("'Sort By' must be changedAt.");
        RuleFor(q => q.Search).Empty().WithMessage("The history has no search.");
    }
}
