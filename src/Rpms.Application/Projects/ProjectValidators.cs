using FluentValidation;
using Rpms.Application.Common;
using Rpms.Contracts.Projects;
using Rpms.Domain.Enums;

namespace Rpms.Application.Projects;

public sealed class ProjectListQueryValidator : ListQueryRules<ProjectListQuery>
{
    private static readonly string[] SortFields = ["projectcode", "title", "status", "startdate", "enddate"];

    public ProjectListQueryValidator()
    {
        RuleFor(q => q.Status).Must(s => s is null || EnumText.TryParse<ProjectStatus>(s, out _))
            .WithMessage("'Status' is not a project status.");
        RuleFor(q => q.ResearchField).Must(s => s is null || EnumText.TryParse<ResearchField>(s, out _))
            .WithMessage("'Research Field' is not one of the 6 fields.");
        RuleFor(q => q.SortBy).Must(s => s is null || SortFields.Contains(s.ToLowerInvariant()))
            .WithMessage("'Sort By' must be one of: projectCode, title, status, startDate, endDate.");
        RuleFor(q => q.To).Must((q, to) => to >= q.From).When(q => q.From is not null && q.To is not null)
            .WithMessage("'To' must not be earlier than 'From'.");
    }
}

public sealed class FinalEvaluationRequestValidator : AbstractValidator<FinalEvaluationRequest>
{
    public FinalEvaluationRequestValidator()
    {
        RuleFor(x => x.Score).Cascade(CascadeMode.Stop).NotNull().InclusiveBetween(0, 100)
            .Must(v => decimal.Round(v!.Value, 2) == v.Value).WithMessage("'Score' has at most 2 decimal places.");
        RuleFor(x => x.Comments).MaximumLength(4000);
    }
}

public sealed class CancelProjectRequestValidator : AbstractValidator<CancelProjectRequest>
{
    public CancelProjectRequestValidator()
    {
        RuleFor(x => x.Reason).NotEmpty().MaximumLength(1000);
    }
}
