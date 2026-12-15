using FluentValidation;
using Rpms.Application.Common;
using Rpms.Contracts.Users;
using Rpms.Domain;

namespace Rpms.Application.Users;

public sealed class UserListQueryValidator : ListQueryRules<UserListQuery>
{
    public UserListQueryValidator()
    {
        RuleFor(q => q.Role).Must(r => r is null || Roles.All.Contains(r)).WithMessage("'Role' must be one of the 6 system roles.");
    }
}

public sealed class CreateUserRequestValidator : AbstractValidator<CreateUserRequest>
{
    public CreateUserRequestValidator()
    {
        RuleFor(x => x.Email).NotEmpty().EmailAddress().MaximumLength(256);
        // Mirrors the Identity password options (SRS 4.3); Identity stays the final judge.
        RuleFor(x => x.Password).NotEmpty().MaximumLength(128).MinimumLength(8)
            .Matches("[A-Z]").WithMessage("'Password' must contain an upper-case letter.")
            .Matches("[a-z]").WithMessage("'Password' must contain a lower-case letter.")
            .Matches("[0-9]").WithMessage("'Password' must contain a digit.");
        RuleFor(x => x.Roles).SetValidator(new RoleSetValidator());
    }
}

public sealed class UpdateUserRolesRequestValidator : AbstractValidator<UpdateUserRolesRequest>
{
    public UpdateUserRolesRequestValidator()
    {
        RuleFor(x => x.Roles).SetValidator(new RoleSetValidator());
    }
}

/// <summary>At least one role, each of the 6 system roles, no duplicates.</summary>
internal sealed class RoleSetValidator : AbstractValidator<IReadOnlyList<string>>
{
    public RoleSetValidator()
    {
        RuleFor(r => r).NotNull().NotEmpty().WithMessage("'Roles' must contain at least one role.");
        RuleFor(r => r)
            .Must(r => r.All(Roles.All.Contains)).WithMessage("'Roles' may only contain ROLE_RES, ROLE_PI, ROLE_REV, ROLE_RO, ROLE_COM, ROLE_ADM.")
            .Must(r => r.Distinct().Count() == r.Count).WithMessage("'Roles' must not contain duplicates.")
            .When(r => r is not null);
    }
}
