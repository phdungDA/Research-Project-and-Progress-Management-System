using FluentValidation;
using Rpms.Application.Common;
using Rpms.Contracts.Reviews;
using Rpms.Domain.Enums;

namespace Rpms.Application.Reviews;

public sealed class AssignReviewersRequestValidator : AbstractValidator<AssignReviewersRequest>
{
    public AssignReviewersRequestValidator()
    {
        // The minimum of 2 is a business rule (BR-07, 422), so it is checked by the service.
        RuleFor(x => x.ReviewerIds).Cascade(CascadeMode.Stop).NotEmpty()
            .Must(ids => ids.Count <= 20).WithMessage("Assign at most 20 reviewers at a time.")
            .Must(ids => ids.All(id => id > 0)).WithMessage("Each reviewer id must be positive.")
            .Must(ids => ids.Distinct().Count() == ids.Count).WithMessage("'Reviewer Ids' must not contain duplicates.");
    }
}

public sealed class SaveScoresRequestValidator : AbstractValidator<SaveScoresRequest>
{
    public SaveScoresRequestValidator()
    {
        RuleFor(x => x.Scores).Cascade(CascadeMode.Stop).NotNull()
            .Must(s => s.All(x => x is not null && x.CriterionId > 0)).WithMessage("Each score needs a criterion id.")
            .Must(s => s.All(x => x.Score >= 0 && x.Score <= 999.99m && decimal.Round(x.Score, 2) == x.Score))
            .WithMessage("Each score must be 0 or more with at most 2 decimal places.")
            .Must(s => s.All(x => x.Comment is null || x.Comment.Length <= 2000))
            .WithMessage("Each criterion comment has at most 2000 characters.")
            .Must(s => s.Select(x => x.CriterionId).Distinct().Count() == s.Count)
            .WithMessage("Each criterion may appear only once.");
        RuleFor(x => x.Comments).MaximumLength(4000);
        RuleFor(x => x.Recommendation).Must(v => v is null || EnumText.TryParse<Recommendation>(v, out _))
            .WithMessage("'Recommendation' must be FUND, REVISE or REJECT.");
    }
}

public sealed class DeclineReviewRequestValidator : AbstractValidator<DeclineReviewRequest>
{
    public DeclineReviewRequestValidator()
    {
        RuleFor(x => x.Reason).NotEmpty().Must(v => EnumText.TryParse<DeclineReason>(v, out _))
            .WithMessage("'Reason' must be COI or OTHER.");
        RuleFor(x => x.Note).MaximumLength(1000);
    }
}

public sealed class ReviewListQueryValidator : ListQueryRules<ReviewListQuery>
{
    private static readonly string[] SortFields = ["assignedat", "duedate", "status", "totalscore"];

    public ReviewListQueryValidator()
    {
        RuleFor(q => q.Status).Must(s => s is null || EnumText.TryParse<ReviewStatus>(s, out _))
            .WithMessage("'Status' is not a review status.");
        RuleFor(q => q.SortBy).Must(s => s is null || SortFields.Contains(s.ToLowerInvariant()))
            .WithMessage("'Sort By' must be one of: assignedAt, dueDate, status, totalScore.");
    }
}
