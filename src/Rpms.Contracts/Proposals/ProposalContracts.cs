using Rpms.Contracts.Common;

namespace Rpms.Contracts.Proposals;

/// <summary>
/// Query of GET /api/v1/proposals (SRS 7.1). Enum filters use the API text form (SUBMITTED, ENGINEERING_TECHNOLOGY);
/// from/to filter on the submission date (Vietnam time); search matches the title.
/// </summary>
public class ProposalListQuery : ListQuery
{
    public string? Status { get; set; }

    public int? CallId { get; set; }

    public int? OrgId { get; set; }

    public string? ResearchField { get; set; }

    public DateOnly? From { get; set; }

    public DateOnly? To { get; set; }
}

public sealed record ProposalSummaryResponse(
    int ProposalId,
    string Title,
    int CallId,
    string CallCode,
    string OrgCode,
    string? PiName,
    string ResearchField,
    string Status,
    int RoundNo,
    decimal RequestedBudget,
    DateTime? SubmittedAt,
    DateTime CreatedAt);

public sealed record ProposalMemberResponse(int ResearcherId, string FullName, string Email, string OrgCode, bool IsPi);

public sealed record ProposalMilestoneDto(string Code, string Title, int TargetMonth);

public sealed record ProposalBudgetItemDto(string Category, decimal Amount);

/// <summary>One proposal with everything the editor needs. Send <c>RowVersion</c> back with PUT /proposals/{id}.</summary>
public sealed record ProposalDetailResponse(
    int ProposalId,
    int CallId,
    string CallCode,
    string CallTitle,
    int OrgId,
    string OrgCode,
    string Title,
    string ResearchField,
    int DurationMonths,
    decimal RequestedBudget,
    string Status,
    int RoundNo,
    DateTime? SubmittedAt,
    DateTime CreatedAt,
    DateTime UpdatedAt,
    byte[] RowVersion,
    IReadOnlyList<ProposalMemberResponse> Members,
    IReadOnlyList<string> Keywords,
    IReadOnlyList<ProposalMilestoneDto> Milestones,
    IReadOnlyList<ProposalBudgetItemDto> BudgetItems);

/// <summary>
/// Body of POST /api/v1/proposals. The requested budget is the sum of <c>BudgetItems</c>.
/// <c>PiResearcherId</c> is required for a creator without ROLE_PI; a creator with ROLE_PI is the PI automatically.
/// </summary>
public sealed record CreateProposalRequest(
    int CallId,
    string Title,
    string ResearchField,
    int DurationMonths,
    IReadOnlyList<ProposalBudgetItemDto> BudgetItems,
    IReadOnlyList<string> Keywords,
    IReadOnlyList<ProposalMilestoneDto> Milestones,
    int? PiResearcherId = null);

/// <summary>Body of PUT /api/v1/proposals/{id}: the whole content (the call and the members cannot be changed here).</summary>
public sealed record UpdateProposalRequest(
    string Title,
    string ResearchField,
    int DurationMonths,
    IReadOnlyList<ProposalBudgetItemDto> BudgetItems,
    IReadOnlyList<string> Keywords,
    IReadOnlyList<ProposalMilestoneDto> Milestones,
    byte[] RowVersion);

public sealed record ProposalMemberRequest(int ResearcherId, bool IsPi);

/// <summary>Body of PUT /api/v1/proposals/{id}/members: the complete member list, including the current PI.</summary>
public sealed record ReplaceMembersRequest(IReadOnlyList<ProposalMemberRequest> Members);
