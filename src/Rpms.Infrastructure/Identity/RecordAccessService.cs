using Microsoft.EntityFrameworkCore;
using Rpms.Application.Common;
using Rpms.Domain.Enums;

namespace Rpms.Infrastructure.Identity;

/// <inheritdoc />
public sealed class RecordAccessService(IRpmsDbContext db, ICurrentUser user) : IRecordAccessService
{
    public Task<int?> GetCurrentResearcherIdAsync(CancellationToken ct)
    {
        var userId = user.UserId;
        return db.Researchers
            .AsNoTracking()
            .Where(r => r.UserId == userId)
            .Select(r => (int?)r.ResearcherId)
            .SingleOrDefaultAsync(ct);
    }

    public Task<bool> IsProposalMemberAsync(int proposalId, CancellationToken ct)
    {
        var userId = user.UserId;
        return db.ProposalMembers.AnyAsync(m => m.ProposalId == proposalId && m.Researcher!.UserId == userId, ct);
    }

    public Task<bool> IsProposalPiAsync(int proposalId, CancellationToken ct)
    {
        var userId = user.UserId;
        return db.ProposalMembers.AnyAsync(
            m => m.ProposalId == proposalId && m.IsPi && m.Researcher!.UserId == userId, ct);
    }

    public Task<bool> IsProjectMemberAsync(int projectId, CancellationToken ct)
    {
        var userId = user.UserId;
        return db.Projects.AnyAsync(
            p => p.ProjectId == projectId && p.Proposal!.Members.Any(m => m.Researcher!.UserId == userId), ct);
    }

    public Task<bool> IsProjectPiAsync(int projectId, CancellationToken ct)
    {
        var userId = user.UserId;
        return db.Projects.AnyAsync(
            p => p.ProjectId == projectId && p.Proposal!.Members.Any(m => m.IsPi && m.Researcher!.UserId == userId), ct);
    }

    public Task<bool> IsAssignedReviewerAsync(int reviewId, CancellationToken ct)
    {
        var userId = user.UserId;
        return db.Reviews.AnyAsync(r => r.ReviewId == reviewId && r.Reviewer!.Researcher!.UserId == userId, ct);
    }

    public Task<bool> IsAssignedToProposalAsync(int proposalId, CancellationToken ct)
    {
        var userId = user.UserId;
        return db.Reviews.AnyAsync(
            r => r.ProposalId == proposalId
                 && r.Status != ReviewStatus.Declined
                 && r.Reviewer!.Researcher!.UserId == userId,
            ct);
    }

    public Task<bool> IsCallCommitteeAsync(int callId, CancellationToken ct)
    {
        var userId = user.UserId;
        return db.CallCommittees.AnyAsync(c => c.CallId == callId && c.UserId == userId, ct);
    }

    public Task<bool> IsProposalCommitteeAsync(int proposalId, CancellationToken ct)
    {
        var userId = user.UserId;
        return db.Proposals.AnyAsync(
            p => p.ProposalId == proposalId && p.Call!.Committee.Any(c => c.UserId == userId), ct);
    }

    public Task<bool> IsProjectCommitteeAsync(int projectId, CancellationToken ct)
    {
        var userId = user.UserId;
        return db.Projects.AnyAsync(
            p => p.ProjectId == projectId && p.Proposal!.Call!.Committee.Any(c => c.UserId == userId), ct);
    }
}
