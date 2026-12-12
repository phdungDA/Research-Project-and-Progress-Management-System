using System.Globalization;
using FluentValidation;
using Rpms.Application.Common;
using Rpms.Contracts.Reports;
using Rpms.Domain.Enums;

namespace Rpms.Application.Reports;

public abstract class ReportQueryRules<TQuery> : AbstractValidator<TQuery>
    where TQuery : ReportQuery
{
    protected ReportQueryRules()
    {
        RuleFor(q => q.To).Must((q, to) => to is null || q.From is null || to >= q.From)
            .WithMessage("'To' must not be before 'From'.");
        RuleFor(q => q.OrgId).GreaterThan(0).When(q => q.OrgId is not null);
        RuleFor(q => q.CallId).GreaterThan(0).When(q => q.CallId is not null);
        RuleFor(q => q.ResearchField).Must(f => f is null || EnumText.TryParse<ResearchField>(f, out _))
            .WithMessage("'Research Field' is not a known research field.");
    }
}

public sealed class ReportQueryValidator : ReportQueryRules<ReportQuery>;

public sealed class ReportExportQueryValidator : ReportQueryRules<ReportExportQuery>
{
    public static readonly string[] Formats = ["json", "xml", "csv", "pdf"];

    public ReportExportQueryValidator()
    {
        RuleFor(q => q.Format).Must(f => Formats.Contains(f?.ToLowerInvariant()))
            .WithMessage("'Format' must be json, xml, csv or pdf.");
    }
}

public sealed class DrilldownQueryValidator : ReportQueryRules<DrilldownQuery>
{
    public DrilldownQueryValidator()
    {
        RuleFor(q => q.Metric).Must(m => DrilldownQuery.Metrics.Contains(m, StringComparer.OrdinalIgnoreCase))
            .WithMessage($"'Metric' must be one of: {string.Join(", ", DrilldownQuery.Metrics)}.");
        RuleFor(q => q.Category).Must(c => c is null || EnumText.TryParse<BudgetCategory>(c, out _))
            .WithMessage("'Category' is not a known budget category.");
        RuleFor(q => q.Month).Must(m => m is null || DateTime.TryParseExact(
                m, "yyyy-MM", CultureInfo.InvariantCulture, DateTimeStyles.None, out _))
            .WithMessage("'Month' must be yyyy-MM.");
        RuleFor(q => q.Page).GreaterThanOrEqualTo(1);
        RuleFor(q => q.PageSize).InclusiveBetween(1, 100);
        RuleFor(q => q.Status).MaximumLength(30);
    }
}
