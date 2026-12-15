using FluentValidation;
using Rpms.Application.Common;
using Rpms.Contracts.Calls;
using Rpms.Domain.Enums;

namespace Rpms.Application.Calls;

public sealed class CallListQueryValidator : ListQueryRules<CallListQuery>
{
    private static readonly string[] SortFields = ["code", "title", "fiscalyear", "opendate", "closedate", "maxbudget", "status", "createdat"];

    public CallListQueryValidator()
    {
        RuleFor(q => q.Status)
            .Must(s => s is null || EnumText.TryParse<CallStatus>(s, out _))
            .WithMessage("'Status' must be DRAFT, PUBLISHED or CLOSED.");
        RuleFor(q => q.SortBy)
            .Must(s => s is null || SortFields.Contains(s.ToLowerInvariant()))
            .WithMessage("'Sort By' must be one of: code, title, fiscalYear, openDate, closeDate, maxBudget, status, createdAt.");
        RuleFor(q => q.FiscalYear).InclusiveBetween(2000, 2100).When(q => q.FiscalYear is not null);
    }
}

/// <summary>Format checks only. open_date &lt; close_date is BR-04 and is checked by the service (422).</summary>
public sealed class CallRequestValidator : AbstractValidator<CallRequest>
{
    public CallRequestValidator()
    {
        RuleFor(x => x.Code).NotEmpty().MaximumLength(50).Matches("^[A-Z0-9][A-Z0-9\\-_]{1,49}$")
            .WithMessage("'Code' needs 2 to 50 upper-case letters, digits, '-' or '_' (as in proposal_metadata.xsd).");
        RuleFor(x => x.Title).NotEmpty().MaximumLength(300);
        RuleFor(x => x.FiscalYear).InclusiveBetween(2000, 2100);
        RuleFor(x => x.OpenDate).NotEqual(default(DateOnly)).WithMessage("'Open Date' is required.");
        RuleFor(x => x.CloseDate).NotEqual(default(DateOnly)).WithMessage("'Close Date' is required.");
        RuleFor(x => x.MaxBudget).GreaterThan(0).PrecisionScale(18, 2, ignoreTrailingZeros: true);
    }
}

public sealed class ReplaceCriteriaRequestValidator : AbstractValidator<ReplaceCriteriaRequest>
{
    public const int MaxCriteria = 20;

    public ReplaceCriteriaRequestValidator()
    {
        RuleFor(x => x.Criteria).NotNull().Must(c => c is null || c.Count <= MaxCriteria)
            .WithMessage($"A call can have at most {MaxCriteria} criteria.");
        RuleForEach(x => x.Criteria).SetValidator(new CriterionRequestValidator());
    }
}

public sealed class CriterionRequestValidator : AbstractValidator<CriterionRequest>
{
    public CriterionRequestValidator()
    {
        RuleFor(x => x.Name).NotEmpty().MaximumLength(200);
        RuleFor(x => x.Description).MaximumLength(1000);
        RuleFor(x => x.WeightPercent).GreaterThan(0).LessThanOrEqualTo(100).PrecisionScale(5, 2, ignoreTrailingZeros: true);
        RuleFor(x => x.MaxScore).GreaterThan(0).LessThanOrEqualTo(100).PrecisionScale(5, 2, ignoreTrailingZeros: true);
    }
}

public sealed class ReplaceCommitteeRequestValidator : AbstractValidator<ReplaceCommitteeRequest>
{
    public const int MaxMembers = 50;

    public ReplaceCommitteeRequestValidator()
    {
        RuleFor(x => x.UserIds).NotNull();
        RuleFor(x => x.UserIds)
            .Must(ids => ids.Count <= MaxMembers).WithMessage($"A committee can have at most {MaxMembers} members.")
            .Must(ids => ids.Distinct().Count() == ids.Count).WithMessage("'User Ids' must not contain duplicates.")
            .Must(ids => ids.All(id => id > 0)).WithMessage("'User Ids' must be positive account ids.")
            .When(x => x.UserIds is not null);
    }
}
