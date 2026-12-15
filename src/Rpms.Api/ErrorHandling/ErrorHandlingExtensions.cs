using System.Diagnostics;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Infrastructure;
using Rpms.Domain;

namespace Rpms.Api.ErrorHandling;

public static class ErrorHandlingExtensions
{
    /// <summary>ProblemDetails for exceptions, binding errors and bare 401/403/404 responses, always with a traceId.</summary>
    public static IServiceCollection AddRpmsErrorHandling(this IServiceCollection services)
    {
        services.AddExceptionHandler<RpmsExceptionHandler>();
        services.AddProblemDetails(options => options.CustomizeProblemDetails = context =>
        {
            context.ProblemDetails.Extensions["traceId"] = Activity.Current?.Id ?? context.HttpContext.TraceIdentifier;

            // 415 comes from the framework (wrong or missing Content-Type), so no exception names its code (SRS 7.1).
            if (context.ProblemDetails.Status == StatusCodes.Status415UnsupportedMediaType)
            {
                context.ProblemDetails.Extensions.TryAdd("errorCode", ErrorCodes.Validation);
            }
        });

        services.Configure<ApiBehaviorOptions>(options =>
            options.InvalidModelStateResponseFactory = context =>
            {
                var errors = context.ModelState
                    .Where(entry => entry.Value is { Errors.Count: > 0 })
                    .ToDictionary(
                        entry => RpmsExceptionHandler.ToCamelPath(entry.Key),
                        entry => entry.Value!.Errors.Select(e => string.IsNullOrEmpty(e.ErrorMessage) ? "The value is invalid." : e.ErrorMessage).ToArray());

                var problem = RpmsExceptionHandler.ValidationProblem(errors);
                problem.Instance = context.HttpContext.Request.Path;
                problem.Extensions["traceId"] = Activity.Current?.Id ?? context.HttpContext.TraceIdentifier;
                return new ObjectResult(problem) { StatusCode = StatusCodes.Status400BadRequest, ContentTypes = { "application/problem+json" } };
            });

        services.AddScoped<ValidationFilter>();
        services.Configure<Microsoft.AspNetCore.Mvc.MvcOptions>(options => options.Filters.AddService<ValidationFilter>());
        return services;
    }
}
