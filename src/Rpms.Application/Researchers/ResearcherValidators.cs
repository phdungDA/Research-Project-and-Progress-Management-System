using FluentValidation;
using Rpms.Application.Common;
using Rpms.Contracts.Researchers;
using Rpms.Domain;

namespace Rpms.Application.Researchers;

public sealed class ResearcherRequestValidator : AbstractValidator<ResearcherRequest>
{
    public ResearcherRequestValidator()
    {
        RuleFor(x => x.OrgId).GreaterThan(0);
        // Name and email follow proposal_metadata.xsd, so exported proposals stay valid.
        RuleFor(x => x.FullName).NotEmpty().MaximumLength(200);
        RuleFor(x => x.Email).NotEmpty().MaximumLength(256).Matches(@"^[^@\s]+@[^@\s\.]+(\.[^@\s\.]+)+\z")
            .WithMessage("'Email' is not a valid email address.");
        RuleFor(x => x.AcademicTitle).MaximumLength(50);
        RuleFor(x => x.Orcid).Matches(@"^\d{4}-\d{4}-\d{4}-\d{3}[\dX]\z").When(x => !string.IsNullOrEmpty(x.Orcid))
            .WithMessage("'Orcid' must look like 0000-0002-1825-0097.");
        RuleFor(x => x.UserId).GreaterThan(0).When(x => x.UserId is not null);
    }
}

public sealed class CreateReviewerRequestValidator : AbstractValidator<CreateReviewerRequest>
{
    public CreateReviewerRequestValidator()
    {
        RuleFor(x => x.ResearcherId).GreaterThan(0);
        RuleFor(x => x.MaxQuota).GreaterThan(0);
        RuleFor(x => x.ExpertiseAreas).MaximumLength(500);
    }
}

public sealed class ResearcherListQueryValidator : ListQueryRules<ResearcherListQuery>
{
    private static readonly string[] SortFields = ["fullname", "email"];

    public ResearcherListQueryValidator()
    {
        RuleFor(q => q.SortBy).Must(s => s is null || SortFields.Contains(s.ToLowerInvariant()))
            .WithMessage("'Sort By' must be one of: fullName, email.");
        RuleFor(q => q.Role).Must(r => r is null || Roles.All.Contains(r.Trim()))
            .WithMessage($"'Role' must be one of: {string.Join(", ", Roles.All)}.");
    }
}

public sealed class ReviewerListQueryValidator : ListQueryRules<ReviewerListQuery>
{
    private static readonly string[] SortFields = ["fullname", "maxquota"];

    public ReviewerListQueryValidator()
    {
        RuleFor(q => q.SortBy).Must(s => s is null || SortFields.Contains(s.ToLowerInvariant()))
            .WithMessage("'Sort By' must be one of: fullName, maxQuota.");
    }
}
