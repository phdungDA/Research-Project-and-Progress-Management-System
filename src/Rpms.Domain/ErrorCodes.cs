namespace Rpms.Domain;

/// <summary>
/// Every error code returned in ProblemDetails.errorCode (SRS 6.2, 7.1, AGENTS.md section 7).
/// Use these constants; never write "ERR_..." string literals elsewhere.
/// </summary>
public static class ErrorCodes
{
    // 400
    public const string Validation = "ERR_VALIDATION";
    public const string XmlSchemaInvalid = "ERR_XML_SCHEMA_INVALID";

    // 403
    public const string ForbiddenResource = "ERR_FORBIDDEN_RESOURCE";
    public const string NotProjectPi = "ERR_NOT_PROJECT_PI";
    public const string CommitteeUnauthorized = "ERR_COMMITTEE_UNAUTHORIZED";

    // 404
    public const string NotFound = "ERR_NOT_FOUND";

    // 409
    public const string InvalidStateTransition = "ERR_INVALID_STATE_TRANSITION";
    public const string ConcurrencyConflict = "ERR_CONCURRENCY_CONFLICT";
    public const string CoiNotConfirmed = "ERR_COI_NOT_CONFIRMED";

    // 422 — business rules BR-01 → BR-10
    public const string ReviewerCoiDetected = "ERR_REVIEWER_COI_DETECTED";
    public const string PiRequiredSingle = "ERR_PI_REQUIRED_SINGLE";
    public const string PiRoleRequired = "ERR_PI_ROLE_REQUIRED";
    public const string BudgetExceeded = "ERR_BUDGET_EXCEEDED";
    public const string BudgetBelowSpent = "ERR_BUDGET_BELOW_SPENT";
    public const string InvalidDateRange = "ERR_INVALID_DATE_RANGE";
    public const string CriterionWeightSum = "ERR_CRITERION_WEIGHT_SUM";
    public const string MinReviewers = "ERR_MIN_REVIEWERS";
    public const string ReviewerQuota = "ERR_REVIEWER_QUOTA";
    public const string ReviewsIncomplete = "ERR_REVIEWS_INCOMPLETE";
    public const string ProjectNotReady = "ERR_PROJECT_NOT_READY";
    public const string XmlUnknownResearcher = "ERR_XML_UNKNOWN_RESEARCHER";
}
