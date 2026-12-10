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
