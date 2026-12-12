using FluentValidation;
using FluentValidation.Results;
using Microsoft.EntityFrameworkCore;
using Rpms.Application.Common;
using Rpms.Contracts.Common;
using Rpms.Contracts.Researchers;
using Rpms.Domain;
using Rpms.Domain.Enums;
using Rpms.Domain.Researchers;

namespace Rpms.Application.Researchers;

public sealed class ResearcherService(IRpmsDbContext db, IUserDirectory userDirectory) : IResearcherService
{
    public async Task<PagedResult<ResearcherResponse>> ListAsync(ResearcherListQuery query, CancellationToken ct)
    {
        var researchers = db.Researchers.AsNoTracking();

        if (query.OrgId is { } orgId)
        {
            researchers = researchers.Where(r => r.OrgId == orgId);
        }

        if (!string.IsNullOrWhiteSpace(query.Role))
        {
            var holders = userDirectory.UserIdsInRole(query.Role.Trim());
            researchers = researchers.Where(r => r.UserId != null && holders.Contains(r.UserId.Value));
        }

        if (!string.IsNullOrWhiteSpace(query.Search))
        {
            var term = query.Search.Trim();
            researchers = researchers.Where(r => r.FullName.Contains(term) || r.Email.Contains(term));
        }

        var ordered = (query.SortBy?.ToLowerInvariant(), query.Descending) switch
        {
            ("email", false) => researchers.OrderBy(r => r.Email),
            ("email", true) => researchers.OrderByDescending(r => r.Email),
            (_, true) => researchers.OrderByDescending(r => r.FullName).ThenBy(r => r.ResearcherId),
            _ => researchers.OrderBy(r => r.FullName).ThenBy(r => r.ResearcherId),
        };

        return await Project(ordered).ToPagedResultAsync(query, ct);
    }

    public async Task<ResearcherResponse> GetAsync(int researcherId, CancellationToken ct) =>
        await Project(db.Researchers.AsNoTracking().Where(r => r.ResearcherId == researcherId)).SingleOrDefaultAsync(ct)
        ?? throw new NotFoundException("Researcher", researcherId);

    public async Task<ResearcherResponse> CreateAsync(ResearcherRequest request, CancellationToken ct)
    {
        var researcher = new Researcher();
        await ApplyAsync(researcher, request, ct);
        db.Researchers.Add(researcher);
        await db.SaveChangesAsync(ct);
        return await GetAsync(researcher.ResearcherId, ct);
    }

    public async Task<ResearcherResponse> UpdateAsync(int researcherId, ResearcherRequest request, CancellationToken ct)
    {
        var researcher = await db.Researchers.SingleOrDefaultAsync(r => r.ResearcherId == researcherId, ct)
            ?? throw new NotFoundException("Researcher", researcherId);
        await ApplyAsync(researcher, request, ct);
        await db.SaveChangesAsync(ct);
        return await GetAsync(researcherId, ct);
    }

    public async Task<PagedResult<ReviewerResponse>> ListReviewersAsync(ReviewerListQuery query, CancellationToken ct)
    {
        var reviewers = db.Reviewers.AsNoTracking();

        if (query.OrgId is { } orgId)
        {
            reviewers = reviewers.Where(r => r.Researcher!.OrgId == orgId);
        }

        if (query.IsActive is { } active)
        {
            reviewers = reviewers.Where(r => r.IsActive == active);
        }

        if (!string.IsNullOrWhiteSpace(query.Search))
        {
            var term = query.Search.Trim();
            reviewers = reviewers.Where(r => r.Researcher!.FullName.Contains(term)
                                             || r.Researcher.Email.Contains(term)
                                             || (r.ExpertiseAreas != null && r.ExpertiseAreas.Contains(term)));
        }

        var ordered = (query.SortBy?.ToLowerInvariant(), query.Descending) switch
        {
            ("maxquota", false) => reviewers.OrderBy(r => r.MaxQuota).ThenBy(r => r.ReviewerId),
            ("maxquota", true) => reviewers.OrderByDescending(r => r.MaxQuota).ThenBy(r => r.ReviewerId),
            (_, true) => reviewers.OrderByDescending(r => r.Researcher!.FullName).ThenBy(r => r.ReviewerId),
            _ => reviewers.OrderBy(r => r.Researcher!.FullName).ThenBy(r => r.ReviewerId),
        };

        return await Project(ordered).ToPagedResultAsync(query, ct);
    }

    public async Task<ReviewerResponse> CreateReviewerAsync(CreateReviewerRequest request, CancellationToken ct)
    {
        var researcher = await db.Researchers.AsNoTracking()
            .SingleOrDefaultAsync(r => r.ResearcherId == request.ResearcherId, ct)
            ?? throw Invalid("ResearcherId", $"Researcher {request.ResearcherId} does not exist.");
        if (await db.Reviewers.AnyAsync(r => r.ResearcherId == request.ResearcherId, ct))
        {
            throw Invalid("ResearcherId", "This researcher is already registered as a reviewer.");
        }

        if (!await HoldsReviewerRoleAsync(researcher.UserId, ct))
        {
            throw Invalid("ResearcherId", $"The researcher needs an account with {Roles.Reviewer}.");
        }

        var reviewer = new Reviewer
        {
            ResearcherId = request.ResearcherId,
            MaxQuota = request.MaxQuota,
            ExpertiseAreas = Clean(request.ExpertiseAreas),
        };
        db.Reviewers.Add(reviewer);
        await db.SaveChangesAsync(ct);

        return await Project(db.Reviewers.AsNoTracking().Where(r => r.ReviewerId == reviewer.ReviewerId)).SingleAsync(ct);
    }

    private async Task ApplyAsync(Researcher researcher, ResearcherRequest request, CancellationToken ct)
    {
        var email = request.Email.Trim();
        var id = researcher.ResearcherId;
        if (!await db.Organisations.AnyAsync(o => o.OrgId == request.OrgId, ct))
        {
            throw Invalid("OrgId", $"Unit {request.OrgId} does not exist.");
        }

        if (await db.Researchers.AnyAsync(r => r.Email == email && r.ResearcherId != id, ct))
        {
            throw Invalid("Email", "A researcher with this email already exists.");
        }

        if (request.UserId is { } userId && userId != researcher.UserId)
        {
            if (!await AccountExistsAsync(userId, ct))
            {
                throw Invalid("UserId", $"Account {userId} does not exist.");
            }

            if (await db.Researchers.AnyAsync(r => r.UserId == userId && r.ResearcherId != id, ct))
            {
                throw Invalid("UserId", "This account already has a researcher profile.");
            }
        }

        // The link is what makes the account a member (or the PI) of its proposals and projects.
        if (request.UserId is null && researcher.UserId is not null
            && await db.ProposalMembers.AnyAsync(x => x.ResearcherId == id, ct))
        {
            throw Invalid("UserId", "This researcher is a member of a proposal, so the account cannot be unlinked.");
        }

        // A registered reviewer must keep an account that can review.
        if (id != 0 && request.UserId != researcher.UserId
            && await db.Reviewers.AnyAsync(r => r.ResearcherId == id, ct)
            && !await HoldsReviewerRoleAsync(request.UserId, ct))
        {
            throw Invalid("UserId", $"This researcher is a reviewer, so the account must hold {Roles.Reviewer}.");
        }

        researcher.OrgId = request.OrgId;
        researcher.FullName = request.FullName.Trim();
        researcher.Email = email;
        researcher.AcademicTitle = Clean(request.AcademicTitle);
        researcher.Orcid = Clean(request.Orcid);
        researcher.UserId = request.UserId;
    }

    private async Task<bool> HoldsReviewerRoleAsync(int? userId, CancellationToken ct) =>
        userId is { } id && (await userDirectory.GetUserIdsInRoleAsync([id], Roles.Reviewer, ct)).Contains(id);

    /// <summary>Every account has at least one role (SRS 7.2 POST /users).</summary>
    private async Task<bool> AccountExistsAsync(int userId, CancellationToken ct)
    {
        foreach (var role in Roles.All)
        {
            if ((await userDirectory.GetUserIdsInRoleAsync([userId], role, ct)).Count > 0)
            {
                return true;
            }
        }

        return false;
    }

    private static IQueryable<ResearcherResponse> Project(IQueryable<Researcher> researchers) =>
        researchers.Select(r => new ResearcherResponse(
            r.ResearcherId, r.UserId, r.OrgId, r.Organisation!.Code, r.FullName, r.Email, r.AcademicTitle, r.Orcid,
            r.Reviewer == null ? null : r.Reviewer.ReviewerId));

    private IQueryable<ReviewerResponse> Project(IQueryable<Reviewer> reviewers) =>
        reviewers.Select(r => new ReviewerResponse(
            r.ReviewerId, r.ResearcherId, r.Researcher!.FullName, r.Researcher.Email, r.Researcher.OrgId,
            r.Researcher.Organisation!.Code, r.ExpertiseAreas, r.MaxQuota,
            db.Reviews.Count(x => x.ReviewerId == r.ReviewerId && x.Status == ReviewStatus.Assigned),
            r.IsActive));

    private static string? Clean(string? text) => string.IsNullOrWhiteSpace(text) ? null : text.Trim();

    private static ValidationException Invalid(string property, string message) =>
        new([new ValidationFailure(property, message)]);
}
