using Rpms.Domain;

namespace Rpms.Application.Common;

/// <summary>
/// Record-level permission checks shared by every module (SRS 4.4, AGENTS.md section 8). The role Policy on the
/// controller says which role may call the function; these checks say whether the caller may touch THIS record.
/// They answer for the signed-in user. Services load the record first (404 when missing), then check.
/// "Own" scope = the caller's Researcher is a Proposal_Member of the proposal (or of the project's proposal).
/// </summary>
public interface IRecordAccessService
{
    /// <summary>Researcher linked to the signed-in account, or null (for example the Admin).</summary>
    Task<int?> GetCurrentResearcherIdAsync(CancellationToken ct);

    Task<bool> IsProposalMemberAsync(int proposalId, CancellationToken ct);

    /// <summary>Member with is_pi = true.</summary>
    Task<bool> IsProposalPiAsync(int proposalId, CancellationToken ct);

    Task<bool> IsProjectMemberAsync(int projectId, CancellationToken ct);

    Task<bool> IsProjectPiAsync(int projectId, CancellationToken ct);

    /// <summary>The Review is assigned to the caller's Reviewer profile.</summary>
    Task<bool> IsAssignedReviewerAsync(int reviewId, CancellationToken ct);

    /// <summary>The caller has a non-declined Review on the proposal.</summary>
    Task<bool> IsAssignedToProposalAsync(int proposalId, CancellationToken ct);

    /// <summary>The caller is in Call_Committee of the Call.</summary>
    Task<bool> IsCallCommitteeAsync(int callId, CancellationToken ct);

    /// <summary>The caller is in the committee of the Call the proposal belongs to.</summary>
    Task<bool> IsProposalCommitteeAsync(int proposalId, CancellationToken ct);

    /// <summary>The caller is in the committee of the Call the project's proposal belongs to.</summary>
    Task<bool> IsProjectCommitteeAsync(int projectId, CancellationToken ct);
}

/// <summary>Throwing versions: 403 with the SRS error code when the check fails.</summary>
public static class RecordAccessExtensions
{
    public static async Task EnsureProposalMemberAsync(this IRecordAccessService access, int proposalId, CancellationToken ct)
    {
        if (!await access.IsProposalMemberAsync(proposalId, ct))
        {
            throw new ForbiddenException($"You are not a member of proposal {proposalId}.");
        }
    }

    public static async Task EnsureProposalPiAsync(this IRecordAccessService access, int proposalId, CancellationToken ct)
    {
        if (!await access.IsProposalPiAsync(proposalId, ct))
        {
            throw new ForbiddenException($"Only the PI of proposal {proposalId} may do this.", ErrorCodes.NotProjectPi);
        }
    }

    public static async Task EnsureProjectMemberAsync(this IRecordAccessService access, int projectId, CancellationToken ct)
    {
        if (!await access.IsProjectMemberAsync(projectId, ct))
        {
            throw new ForbiddenException($"You are not a member of project {projectId}.");
        }
    }

    public static async Task EnsureProjectPiAsync(this IRecordAccessService access, int projectId, CancellationToken ct)
    {
        if (!await access.IsProjectPiAsync(projectId, ct))
        {
            throw new ForbiddenException($"Only the PI of project {projectId} may do this.", ErrorCodes.NotProjectPi);
        }
    }

    public static async Task EnsureAssignedReviewerAsync(this IRecordAccessService access, int reviewId, CancellationToken ct)
    {
        if (!await access.IsAssignedReviewerAsync(reviewId, ct))
        {
            throw new ForbiddenException($"Review {reviewId} is not assigned to you.");
        }
    }

    public static async Task EnsureCallCommitteeAsync(this IRecordAccessService access, int callId, CancellationToken ct)
    {
        if (!await access.IsCallCommitteeAsync(callId, ct))
        {
            throw new ForbiddenException($"You are not on the committee of call {callId}.", ErrorCodes.CommitteeUnauthorized);
        }
    }

    public static async Task EnsureProposalCommitteeAsync(this IRecordAccessService access, int proposalId, CancellationToken ct)
    {
        if (!await access.IsProposalCommitteeAsync(proposalId, ct))
        {
            throw new ForbiddenException($"You are not on the committee of the call of proposal {proposalId}.", ErrorCodes.CommitteeUnauthorized);
        }
    }

    public static async Task EnsureProjectCommitteeAsync(this IRecordAccessService access, int projectId, CancellationToken ct)
    {
        if (!await access.IsProjectCommitteeAsync(projectId, ct))
        {
            throw new ForbiddenException($"You are not on the committee of the call of project {projectId}.", ErrorCodes.CommitteeUnauthorized);
        }
    }
}
