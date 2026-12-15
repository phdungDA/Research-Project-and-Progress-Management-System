using FluentValidation;
using Rpms.Application.Common;
using Rpms.Contracts.Organisations;
using Rpms.Domain.Enums;

namespace Rpms.Application.Organisations;

public sealed class OrganisationRequestValidator : AbstractValidator<OrganisationRequest>
{
    public OrganisationRequestValidator()
    {
        // Same pattern as OrganisationCode in proposal_metadata.xsd, so exported proposals stay valid.
        RuleFor(x => x.Code).NotEmpty().Matches(@"^[A-Z0-9][A-Z0-9\-_]{1,49}\z")
            .WithMessage("'Code' needs 2 to 50 upper-case letters, digits, '-' or '_'.");
        RuleFor(x => x.Name).NotEmpty().MaximumLength(200);
        RuleFor(x => x.OrgType).NotEmpty().Must(v => EnumText.TryParse<OrgType>(v, out _))
            .WithMessage("'Org Type' must be FACULTY, INSTITUTE, LAB or EXTERNAL.");
        RuleFor(x => x.ParentOrgId).GreaterThan(0).When(x => x.ParentOrgId is not null);
    }
}

public sealed class OrganisationListQueryValidator : ListQueryRules<OrganisationListQuery>
{
    private static readonly string[] SortFields = ["code", "name", "orgtype"];

    public OrganisationListQueryValidator()
    {
        RuleFor(q => q.OrgType).Must(s => s is null || EnumText.TryParse<OrgType>(s, out _))
            .WithMessage("'Org Type' is not an organisation type.");
        RuleFor(q => q.SortBy).Must(s => s is null || SortFields.Contains(s.ToLowerInvariant()))
            .WithMessage("'Sort By' must be one of: code, name, orgType.");
    }
}
