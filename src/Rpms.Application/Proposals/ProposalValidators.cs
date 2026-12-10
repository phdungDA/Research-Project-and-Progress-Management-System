using System.Text.RegularExpressions;
using FluentValidation;
using Rpms.Application.Common;
using Rpms.Contracts.Proposals;
using Rpms.Domain.Enums;

namespace Rpms.Application.Proposals;

/// <summary>
/// Format rules of a proposal. They mirror proposal_metadata.xsd, so every stored proposal can be exported as valid XML.
/// Business rules (BR-02, BR-03, BR-04) are checked by the service on submission.
/// </summary>
public static class ProposalRules
{
    public const int MaxMembers = 20;
    private const string CodePattern = "^[A-Z0-9][A-Z0-9\\-_]{1,49}$";

    public static void Title<T>(this IRuleBuilder<T, string> rule) => rule.NotEmpty()
        .Must(t => t is null || t.Trim().Length is >= 10 and <= 300).WithMessage("'Title' must have 10 to 300 characters.");

    public static void ResearchFieldText<T>(this IRuleBuilder<T, string> rule) =>
        rule.NotEmpty().Must(v => EnumText.TryParse<ResearchField>(v, out _))
            .WithMessage("'Research Field' must be one of the 6 fields, for example ENGINEERING_TECHNOLOGY.");

    public static void Keywords<T>(this IRuleBuilder<T, IReadOnlyList<string>> rule) =>
        rule.NotNull()
            .Must(k => k.Count is >= 3 and <= 10).WithMessage("A proposal needs 3 to 10 keywords.")
            .Must(k => k.All(x => x is not null && x.Trim().Length is >= 2 and <= 50)).WithMessage("Each keyword must have 2 to 50 characters.")
            .Must(k => k.Select(x => x?.Trim()).Distinct(StringComparer.OrdinalIgnoreCase).Count() == k.Count)
            .WithMessage("'Keywords' must not contain duplicates.");

    public static void Budget<T>(this IRuleBuilder<T, IReadOnlyList<ProposalBudgetItemDto>> rule) =>
        rule.NotNull()
            .Must(items => items.Count > 0).WithMessage("A proposal needs at least one budget item.")
            .Must(items => items.All(i => i is not null && EnumText.TryParse<BudgetCategory>(i.Category, out _)))
            .WithMessage("Each category must be PERSONNEL, EQUIPMENT, MATERIALS, TRAVEL, PUBLICATION or OTHER.")
            .Must(items => items.All(i => i is not null && i.Amount > 0 && i.Amount < 1_000_000_000_000_000m && decimal.Round(i.Amount, 2) == i.Amount))
            .WithMessage("Each amount must be greater than 0 with at most 2 decimal places.")
            .Must(items => items.Select(i => i?.Category?.ToUpperInvariant()).Distinct().Count() == items.Count)
            .WithMessage("Each budget category may appear only once.");

    public static void Milestones<T>(this IRuleBuilder<T, IReadOnlyList<ProposalMilestoneDto>> rule, Func<T, int> duration) =>
        rule.NotNull()
            .Must(m => m.Count is >= 1 and <= 20).WithMessage("A proposal needs 1 to 20 milestones.")
            .Must(m => m.All(x => x?.Code is not null && Regex.IsMatch(x.Code, CodePattern)))
            .WithMessage("Each milestone code needs 2 to 50 upper-case letters, digits, '-' or '_'.")
            .Must(m => m.All(x => x is not null && !string.IsNullOrWhiteSpace(x.Title) && x.Title.Length <= 200))
            .WithMessage("Each milestone needs a title of at most 200 characters.")
            .Must((request, m) => m.All(x => x is not null && x.TargetMonth >= 1 && x.TargetMonth <= duration(request)))
            .WithMessage("Each target month must be between 1 and the proposal duration.")
            .Must(m => m.Select(x => x?.Code).Distinct().Count() == m.Count).WithMessage("Milestone codes must be unique.");
}

public sealed class CreateProposalRequestValidator : AbstractValidator<CreateProposalRequest>
{
    public CreateProposalRequestValidator()
    {
        RuleFor(x => x.CallId).GreaterThan(0);
        RuleFor(x => x.Title).Title();
        RuleFor(x => x.ResearchField).ResearchFieldText();
        RuleFor(x => x.DurationMonths).InclusiveBetween(3, 60);
        RuleFor(x => x.BudgetItems).Cascade(CascadeMode.Stop).Budget();
        RuleFor(x => x.Keywords).Cascade(CascadeMode.Stop).Keywords();
        RuleFor(x => x.Milestones).Cascade(CascadeMode.Stop).Milestones(x => x.DurationMonths);
        RuleFor(x => x.PiResearcherId).GreaterThan(0).When(x => x.PiResearcherId is not null);
    }
}

public sealed class UpdateProposalRequestValidator : AbstractValidator<UpdateProposalRequest>
{
    public UpdateProposalRequestValidator()
    {
        RuleFor(x => x.Title).Title();
        RuleFor(x => x.ResearchField).ResearchFieldText();
        RuleFor(x => x.DurationMonths).InclusiveBetween(3, 60);
        RuleFor(x => x.BudgetItems).Cascade(CascadeMode.Stop).Budget();
        RuleFor(x => x.Keywords).Cascade(CascadeMode.Stop).Keywords();
        RuleFor(x => x.Milestones).Cascade(CascadeMode.Stop).Milestones(x => x.DurationMonths);
        RuleFor(x => x.RowVersion).NotEmpty().WithMessage("'Row Version' is required; send the value you read.");
    }
}

public sealed class ReplaceMembersRequestValidator : AbstractValidator<ReplaceMembersRequest>
{
    public ReplaceMembersRequestValidator()
    {
        RuleFor(x => x.Members).Cascade(CascadeMode.Stop).NotNull()
            .Must(m => m.Count is >= 1 and <= ProposalRules.MaxMembers).WithMessage("A proposal has 1 to 20 members.")
            .Must(m => m.All(x => x is not null && x.ResearcherId > 0)).WithMessage("Each member needs a researcher id.")
            .Must(m => m.Select(x => x.ResearcherId).Distinct().Count() == m.Count).WithMessage("'Members' must not contain duplicates.");
    }
}

public sealed class ProposalListQueryValidator : ListQueryRules<ProposalListQuery>
{
    private static readonly string[] SortFields = ["title", "status", "requestedbudget", "submittedat", "createdat", "updatedat"];

    public ProposalListQueryValidator()
    {
        RuleFor(q => q.Status).Must(s => s is null || EnumText.TryParse<ProposalStatus>(s, out _))
            .WithMessage("'Status' is not a proposal status.");
        RuleFor(q => q.ResearchField).Must(s => s is null || EnumText.TryParse<ResearchField>(s, out _))
            .WithMessage("'Research Field' is not one of the 6 fields.");
        RuleFor(q => q.SortBy).Must(s => s is null || SortFields.Contains(s.ToLowerInvariant()))
            .WithMessage("'Sort By' must be one of: title, status, requestedBudget, submittedAt, createdAt, updatedAt.");
        RuleFor(q => q.To).Must((q, to) => to >= q.From).When(q => q.From is not null && q.To is not null)
            .WithMessage("'To' must not be earlier than 'From'.");
        RuleFor(q => q.To).LessThan(DateOnly.MaxValue).When(q => q.To is not null);
    }
}
