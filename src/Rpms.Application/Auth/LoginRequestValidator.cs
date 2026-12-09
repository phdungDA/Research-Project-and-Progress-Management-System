using FluentValidation;
using Rpms.Contracts.Auth;

namespace Rpms.Application.Auth;

/// <summary>Format checks only → 400 ERR_VALIDATION. Whether the credentials are right is decided by Identity (401).</summary>
public sealed class LoginRequestValidator : AbstractValidator<LoginRequest>
{
    public LoginRequestValidator()
    {
        RuleFor(x => x.Email).NotEmpty().EmailAddress().MaximumLength(256);
        RuleFor(x => x.Password).NotEmpty().MaximumLength(128);
    }
}
