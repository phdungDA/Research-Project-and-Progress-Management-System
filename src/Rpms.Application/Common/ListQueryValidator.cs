using FluentValidation;
using Rpms.Contracts.Common;

namespace Rpms.Application.Common;

/// <summary>Paging/sorting rules; a module validator for its own query type inherits this class.</summary>
public abstract class ListQueryRules<TQuery> : AbstractValidator<TQuery>
    where TQuery : ListQuery
{
    protected ListQueryRules()
    {
        RuleFor(q => q.Page).GreaterThanOrEqualTo(1);
        RuleFor(q => q.PageSize).InclusiveBetween(1, ListQuery.MaxPageSize);
        RuleFor(q => q.Search).MaximumLength(200);
        RuleFor(q => q.SortBy).MaximumLength(50);
        RuleFor(q => q.SortDir)
            .Must(d => string.Equals(d, "asc", StringComparison.OrdinalIgnoreCase) || string.Equals(d, "desc", StringComparison.OrdinalIgnoreCase))
            .WithMessage("'Sort Dir' must be 'asc' or 'desc'.");
    }
}

public sealed class ListQueryValidator : ListQueryRules<ListQuery>;
