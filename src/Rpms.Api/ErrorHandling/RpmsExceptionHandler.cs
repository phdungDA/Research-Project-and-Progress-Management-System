using System.Diagnostics;
using FluentValidation;
using Microsoft.AspNetCore.Diagnostics;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Rpms.Application.Common;
using Rpms.Domain;

namespace Rpms.Api.ErrorHandling;

/// <summary>
/// Turns exceptions into RFC 9457 ProblemDetails carrying errorCode and traceId (SRS 7.1, AGENTS.md section 7).
/// The 500 response never exposes the exception message or stack trace; the details go to the log with the traceId.
/// </summary>
public sealed class RpmsExceptionHandler(IProblemDetailsService problemDetails, ILogger<RpmsExceptionHandler> logger) : IExceptionHandler
{
    public async ValueTask<bool> TryHandleAsync(HttpContext httpContext, Exception exception, CancellationToken ct)
    {
        if (exception is OperationCanceledException && httpContext.RequestAborted.IsCancellationRequested)
        {
            httpContext.Response.StatusCode = 499; // client closed the request; nothing to report
            return true;
        }

        var problem = Map(exception);
        if (problem.Status == StatusCodes.Status500InternalServerError)
        {
            logger.LogError(exception, "Unhandled exception. TraceId {TraceId}", Activity.Current?.Id ?? httpContext.TraceIdentifier);
        }

        problem.Instance = httpContext.Request.Path;
        httpContext.Response.StatusCode = problem.Status!.Value;
        return await problemDetails.TryWriteAsync(new ProblemDetailsContext
        {
            HttpContext = httpContext,
            ProblemDetails = problem,
            Exception = exception,
        });
    }

    private static ProblemDetails Map(Exception exception) => exception switch
    {
        ValidationException validation => ValidationProblem(
            validation.Errors
                .GroupBy(e => ToCamelPath(e.PropertyName))
                .ToDictionary(g => g.Key, g => g.Select(e => e.ErrorMessage).Distinct().ToArray())),

        XmlSchemaValidationException xml => Create(400, xml.ErrorCode, "XML does not conform to proposal_metadata.xsd", null,
            ("errors", xml.Errors.Select(e => new { line = e.Line, column = e.Column, message = e.Message }).ToArray())),

        BusinessRuleException ex => Create(422, ex.ErrorCode, "Business rule violated", ex.Message),
        ForbiddenException ex => Create(403, ex.ErrorCode, "Forbidden", ex.Message),
        NotFoundException ex => Create(404, ex.ErrorCode, "Not found", ex.Message),
        StateTransitionException ex => Create(409, ex.ErrorCode, "Conflict", ex.Message),

        DbUpdateConcurrencyException => Create(409, ErrorCodes.ConcurrencyConflict, "Conflict",
            "The record was changed by someone else. Reload it and try again."),

        BadHttpRequestException => Create(400, ErrorCodes.Validation, "The request is malformed", "The request could not be read."),

        _ => Create(500, null, "An unexpected error occurred", "An unexpected error occurred. Quote the traceId when reporting it."),
    };

    /// <summary>400 ERR_VALIDATION with per-field messages, also used for model binding errors.</summary>
    public static ProblemDetails ValidationProblem(IDictionary<string, string[]> errors) =>
        Create(400, ErrorCodes.Validation, "One or more validation errors occurred", "See errors for details.", ("errors", errors));

    private static ProblemDetails Create(int status, string? errorCode, string title, string? detail, params (string Key, object Value)[] extensions)
    {
        var problem = new ProblemDetails { Status = status, Title = title, Detail = detail };
        if (errorCode is not null)
        {
            problem.Type = $"https://rpms.local/errors/{errorCode}";
            problem.Extensions["errorCode"] = errorCode;
        }

        foreach (var (key, value) in extensions)
        {
            problem.Extensions[key] = value;
        }

        return problem;
    }

    /// <summary>"Items[0].UnitCost" → "items[0].unitCost" so field names match the camelCase JSON.</summary>
    public static string ToCamelPath(string path) =>
        string.Join('.', path.Split('.').Select(segment => segment.Length == 0 ? segment : char.ToLowerInvariant(segment[0]) + segment[1..]));
}
