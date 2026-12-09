using Rpms.Domain;

namespace Rpms.Application.Common;

/// <summary>
/// Base of every error the services raise on purpose. The IExceptionHandler in Rpms.Api turns each type
/// into a ProblemDetails response with the right HTTP status and errorCode (AGENTS.md section 7).
/// </summary>
public abstract class RpmsException(string errorCode, string message) : Exception(message)
{
    public string ErrorCode { get; } = errorCode;
}

/// <summary>A business rule BR-01 → BR-10 was violated → 422. Pass an <see cref="ErrorCodes"/> constant.</summary>
public sealed class BusinessRuleException(string errorCode, string message) : RpmsException(errorCode, message);

/// <summary>The caller may not touch this record → 403 (ERR_FORBIDDEN_RESOURCE, ERR_NOT_PROJECT_PI, ERR_COMMITTEE_UNAUTHORIZED).</summary>
public sealed class ForbiddenException(string message, string errorCode = ErrorCodes.ForbiddenResource)
    : RpmsException(errorCode, message);

/// <summary>The record does not exist → 404 ERR_NOT_FOUND.</summary>
public sealed class NotFoundException(string entity, object id)
    : RpmsException(ErrorCodes.NotFound, $"{entity} {id} was not found.");

/// <summary>Wrong status for the operation, or a write conflict → 409 (ERR_INVALID_STATE_TRANSITION, ERR_COI_NOT_CONFIRMED…).</summary>
public sealed class StateTransitionException(string message, string errorCode = ErrorCodes.InvalidStateTransition)
    : RpmsException(errorCode, message);

/// <summary>One XSD error with its position in the file (SRS 7.1).</summary>
public sealed record XmlValidationError(int Line, int Column, string Message);

/// <summary>The XML does not conform to proposal_metadata.xsd → 400 ERR_XML_SCHEMA_INVALID, listing every error.</summary>
public sealed class XmlSchemaValidationException(IReadOnlyList<XmlValidationError> errors)
    : RpmsException(ErrorCodes.XmlSchemaInvalid, "XML does not conform to proposal_metadata.xsd")
{
    public IReadOnlyList<XmlValidationError> Errors { get; } = errors;
}
