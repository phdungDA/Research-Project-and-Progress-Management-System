using FluentValidation;
using Microsoft.AspNetCore.Mvc.Filters;

namespace Rpms.Api.ErrorHandling;

/// <summary>
/// Runs the FluentValidation validator registered for each action argument (request bodies and list queries) and
/// raises ValidationException, which the exception handler turns into 400 ERR_VALIDATION with per-field errors.
/// Validators check format only (required, length, range); business rules belong to the services.
/// </summary>
public sealed class ValidationFilter(IServiceProvider services) : IAsyncActionFilter
{
    public async Task OnActionExecutionAsync(ActionExecutingContext context, ActionExecutionDelegate next)
    {
        foreach (var argument in context.ActionArguments.Values)
        {
            if (argument is null || argument is string || argument.GetType().IsPrimitive)
            {
                continue;
            }

            var validatorType = typeof(IValidator<>).MakeGenericType(argument.GetType());
            if (services.GetService(validatorType) is not IValidator validator)
            {
                continue;
            }

            var result = await validator.ValidateAsync(
                new ValidationContext<object>(argument), context.HttpContext.RequestAborted);
            if (!result.IsValid)
            {
                throw new ValidationException(result.Errors);
            }
        }

        await next();
    }
}
