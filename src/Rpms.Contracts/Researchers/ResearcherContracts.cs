using Rpms.Contracts.Common;

namespace Rpms.Contracts.Researchers;

/// <summary>
/// Query of GET /api/v1/researchers; search matches name or email. <c>Role</c> keeps only researchers whose
/// linked account holds that role, so the Research Office can pick committee members and reviewers.
/// </summary>
public class ResearcherListQuery : ListQuery
{
    public int? OrgId { get; set; }

    public string? Role { get; set; }
}

public sealed record ResearcherResponse(
    int ResearcherId,
    int? UserId,
    int OrgId,
    string OrgCode,
    string FullName,
    string Email,
    string? AcademicTitle,
    string? Orcid,
    int? ReviewerId);

/// <summary>Body of POST and PUT /api/v1/researchers. UserId links the profile to a login account.</summary>
public sealed record ResearcherRequest(
    int OrgId,
    string FullName,
    string Email,
    string? AcademicTitle = null,
    string? Orcid = null,
    int? UserId = null);

/// <summary>Query of GET /api/v1/reviewers; search matches name, email or expertise.</summary>
public class ReviewerListQuery : ListQuery
{
    public int? OrgId { get; set; }

    public bool? IsActive { get; set; }
}

/// <summary><c>OpenReviews</c> counts the ASSIGNED reviews, which must stay below <c>MaxQuota</c> (BR-07).</summary>
public sealed record ReviewerResponse(
    int ReviewerId,
    int ResearcherId,
    string FullName,
    string Email,
    int OrgId,
    string OrgCode,
    string? ExpertiseAreas,
    int MaxQuota,
    int OpenReviews,
    bool IsActive);

/// <summary>Body of POST /api/v1/reviewers. The researcher's account must hold ROLE_REV.</summary>
public sealed record CreateReviewerRequest(int ResearcherId, int MaxQuota, string? ExpertiseAreas = null);
