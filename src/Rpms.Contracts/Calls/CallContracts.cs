using Rpms.Contracts.Common;

namespace Rpms.Contracts.Calls;

/// <summary>Query of GET /api/v1/calls (SRS 7.1): <c>status</c> is DRAFT, PUBLISHED or CLOSED; search matches code or title.</summary>
public class CallListQuery : ListQuery
{
    public string? Status { get; set; }

    public int? FiscalYear { get; set; }
}

/// <summary>Row of the call list (SCR-02).</summary>
public sealed record CallSummaryResponse(
    int CallId,
    string Code,
    string Title,
    int FiscalYear,
    DateOnly OpenDate,
    DateOnly CloseDate,
    decimal MaxBudget,
    string Status,
    DateTime CreatedAt);

public sealed record CriterionResponse(int CriterionId, string Name, string? Description, decimal WeightPercent, decimal MaxScore);

/// <summary>Committee member; name and email come from the linked Researcher profile and are null when there is none.</summary>
public sealed record CommitteeMemberResponse(int UserId, string? FullName, string? Email);

/// <summary>One call with its criteria and committee. <c>WeightTotal</c> is shown live by the criterion grid (BR-06).</summary>
public sealed record CallDetailResponse(
    int CallId,
    string Code,
    string Title,
    int FiscalYear,
    DateOnly OpenDate,
    DateOnly CloseDate,
    decimal MaxBudget,
    string Status,
    DateTime CreatedAt,
    decimal WeightTotal,
    IReadOnlyList<CriterionResponse> Criteria,
    IReadOnlyList<CommitteeMemberResponse> Committee);

/// <summary>Body of POST /calls and PUT /calls/{id}.</summary>
public sealed record CallRequest(
    string Code,
    string Title,
    int FiscalYear,
    DateOnly OpenDate,
    DateOnly CloseDate,
    decimal MaxBudget);

public sealed record CriterionRequest(string Name, string? Description, decimal WeightPercent, decimal MaxScore);

/// <summary>Body of PUT /calls/{id}/criteria: the complete list (replaces the old one).</summary>
public sealed record ReplaceCriteriaRequest(IReadOnlyList<CriterionRequest> Criteria);

/// <summary>Body of PUT /calls/{id}/committee: ids of accounts holding ROLE_COM (replaces the old list).</summary>
public sealed record ReplaceCommitteeRequest(IReadOnlyList<int> UserIds);
