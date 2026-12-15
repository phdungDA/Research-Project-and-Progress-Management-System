using FluentValidation;
using Rpms.Application.Common;
using Rpms.Contracts.Milestones;
using Rpms.Domain.Enums;

namespace Rpms.Application.Milestones;

public sealed class MilestoneListQueryValidator : ListQueryRules<MilestoneListQuery>
{
    private static readonly string[] SortFields = ["code", "title", "duedate", "completionpct", "status"];

    public MilestoneListQueryValidator()
    {
        RuleFor(q => q.Status).Must(s => s is null || EnumText.TryParse<MilestoneStatus>(s, out _))
            .WithMessage("'Status' must be PLANNED, IN_PROGRESS or COMPLETED.");
        RuleFor(q => q.SortBy).Must(s => s is null || SortFields.Contains(s.ToLowerInvariant()))
            .WithMessage("'Sort By' must be one of: code, title, dueDate, completionPct, status.");
    }
}

/// <summary>Format checks only. The due date against the project dates is BR-04 and is checked by the service (422).</summary>
public sealed class MilestoneRequestValidator : AbstractValidator<MilestoneRequest>
{
    public MilestoneRequestValidator()
    {
        // Same code rule as the milestone plan of a proposal, which is copied into the project.
        RuleFor(x => x.Code).NotEmpty().Matches("^[A-Z0-9][A-Z0-9\\-_]{1,49}$")
            .WithMessage("'Code' needs 2 to 50 upper-case letters, digits, '-' or '_'.");
        RuleFor(x => x.Title).NotEmpty().MaximumLength(200);
        RuleFor(x => x.DueDate).NotEqual(default(DateOnly)).WithMessage("'Due Date' is required.");
    }
}

public sealed class MilestoneProgressRequestValidator : AbstractValidator<MilestoneProgressRequest>
{
    public MilestoneProgressRequestValidator()
    {
        RuleFor(x => x.CompletionPct).NotNull().InclusiveBetween(0, 100);
    }
}
