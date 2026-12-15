using Rpms.Contracts.Auth;
using Rpms.Wpf.Api;
using Rpms.Wpf.Auth;

namespace Rpms.Wpf.Reviews;

/// <summary>SCR-04: the Research Office assigns reviewers, a Reviewer works on their reviews.</summary>
public sealed class PeerReviewViewModel(ApiClient api, CurrentUserResponse user)
{
    public AssignmentViewModel? Assignment { get; } =
        user.Roles.Contains(RoleNames.ResearchOffice) ? new AssignmentViewModel(api) : null;

    public MyReviewsViewModel? Reviews { get; } =
        user.Roles.Contains(RoleNames.Reviewer) ? new MyReviewsViewModel(api) : null;

    public bool HasAssignment => Assignment is not null;

    public bool HasReviews => Reviews is not null;

    /// <summary>The first tab the caller has.</summary>
    public int StartTab => Assignment is not null ? 0 : 1;
}
