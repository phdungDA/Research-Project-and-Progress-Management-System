using FluentValidation;
using FluentValidation.Results;
using Microsoft.EntityFrameworkCore;
using Rpms.Application.Common;
using Rpms.Application.History;
using Rpms.Contracts.Common;
using Rpms.Contracts.Reviews;
using Rpms.Domain;
using Rpms.Domain.Enums;
using Rpms.Domain.Organisations;
using Rpms.Domain.Proposals;
using Rpms.Domain.Reviews;

namespace Rpms.Application.Reviews;

public sealed class ReviewService(
    IRpmsDbContext db,
    ICurrentUser user,
    IRecordAccessService access,
    IUserDirectory userDirectory,
    IStatusHistoryService history,
    TimeProvider clock) : IReviewService
{
    private const int MinFirstAssignment = 2;

    // ---- assignment ----

    public async Task<IReadOnlyList<ReviewSummaryResponse>> AssignAsync(
        int proposalId, AssignReviewersRequest request, CancellationToken ct)
    {
        var proposal = await db.Proposals.SingleOrDefaultAsync(p => p.ProposalId == proposalId, ct)
            ?? throw new NotFoundException("Proposal", proposalId);
        if (proposal.Status is not (ProposalStatus.Submitted or ProposalStatus.UnderReview))
        {
            throw new StateTransitionException(
                $"Proposal {proposalId} is {EnumText.ToApi(proposal.Status)}; reviewers are assigned while SUBMITTED or UNDER_REVIEW.");
        }

        var ids = request.ReviewerIds;
        var firstAssignment = proposal.Status == ProposalStatus.Submitted;
        if (firstAssignment && ids.Count < MinFirstAssignment)
        {
            throw new BusinessRuleException(ErrorCodes.MinReviewers,
                $"The first assignment of a round needs at least {MinFirstAssignment} reviewers.");
        }

        if (!firstAssignment && ids.Count != 1)
        {
            throw Invalid("ReviewerIds", "While UNDER_REVIEW, replacement reviewers are added one at a time.");
        }

        var now = clock.GetUtcNow().UtcDateTime;
        if (request.DueDate < DateOnly.FromDateTime(now.AddHours(7))) // Vietnam time
        {
            throw Invalid("DueDate", "'Due Date' must not be in the past.");
        }

        // One transaction: the whole list or nothing, and the review ids are needed for the history (BR-07).
        await using var transaction = await db.Database.BeginTransactionAsync(ct);
        await LockReviewersAsync(ids, ct);
        await EnsureAssignableAsync(proposal, ids, ct);
        var reviews = ids.Select(id => new Review
        {
            ProposalId = proposalId,
            ReviewerId = id,
            RoundNo = proposal.RoundNo,
            Status = ReviewStatus.Assigned,
            AssignedAt = now,
            DueDate = request.DueDate,
        }).ToList();
        db.Reviews.AddRange(reviews);

        if (firstAssignment)
        {
            history.Record<ProposalStatus>(
                WorkflowEntityType.Proposal, proposalId, proposal.Status, ProposalStatus.UnderReview);
            proposal.Status = ProposalStatus.UnderReview;
        }

        proposal.UpdatedAt = now; // bumps row_version, so two assignments at once cannot both succeed
        await db.SaveChangesAsync(ct);

        foreach (var review in reviews)
        {
            history.Record<ReviewStatus>(WorkflowEntityType.Review, review.ReviewId, null, ReviewStatus.Assigned);
        }

        await db.SaveChangesAsync(ct);
        await transaction.CommitAsync(ct);

        var created = reviews.Select(r => r.ReviewId).ToList();
        var rows = await Rows(db.Reviews.AsNoTracking().Where(r => created.Contains(r.ReviewId)).OrderBy(r => r.ReviewId))
            .ToListAsync(ct);
        return rows.Select(ToSummary).ToList();
    }

    /// <summary>
    /// Holds a write lock on each reviewer row until the transaction ends, so assignments of the same reviewer run one
    /// after another and each counts the open reviews left by the one before (BR-07). The update changes nothing;
    /// ids are locked in order so two lists cannot deadlock each other.
    /// </summary>
    private async Task LockReviewersAsync(IReadOnlyList<int> ids, CancellationToken ct)
    {
        foreach (var id in ids.Order())
        {
            await db.Reviewers.Where(r => r.ReviewerId == id)
                .ExecuteUpdateAsync(u => u.SetProperty(r => r.MaxQuota, r => r.MaxQuota), ct);
        }
    }

    /// <summary>BR-01 and BR-07 for every reviewer of the list; the first failure rejects the whole list.</summary>
    private async Task EnsureAssignableAsync(Proposal proposal, IReadOnlyList<int> ids, CancellationToken ct)
    {
        var proposalId = proposal.ProposalId;
        var reviewers = await db.Reviewers.AsNoTracking().Include(r => r.Researcher)
            .Where(r => ids.Contains(r.ReviewerId))
            .ToDictionaryAsync(r => r.ReviewerId, ct);
        var unknown = ids.Where(id => !reviewers.ContainsKey(id)).ToList();
        if (unknown.Count > 0)
        {
            throw Invalid("ReviewerIds", $"Reviewers {string.Join(", ", unknown)} do not exist.");
        }

        var units = await db.Organisations.AsNoTracking().ToDictionaryAsync(o => o.OrgId, ct);
        // BR-01 (2) is about where the PI works now; Proposal.OrgId is their unit when the proposal was created.
        var piUnit = await db.ProposalMembers.Where(m => m.ProposalId == proposalId && m.IsPi)
            .Select(m => m.Researcher!.OrgId).SingleAsync(ct);
        var piFaculty = FacultyRoot.Of(piUnit, units);
        var memberIds = await db.ProposalMembers.Where(m => m.ProposalId == proposalId)
            .Select(m => m.ResearcherId).ToListAsync(ct);
        var declared = await db.CoiDeclarations.Where(c => c.ProposalId == proposalId && ids.Contains(c.ReviewerId))
            .Select(c => c.ReviewerId).ToListAsync(ct);
        var thisRound = await db.Reviews
            .Where(r => r.ProposalId == proposalId && r.RoundNo == proposal.RoundNo && ids.Contains(r.ReviewerId))
            .Select(r => r.ReviewerId).ToListAsync(ct);
        var open = await db.Reviews.Where(r => r.Status == ReviewStatus.Assigned && ids.Contains(r.ReviewerId))
            .GroupBy(r => r.ReviewerId)
            .Select(g => new { ReviewerId = g.Key, Count = g.Count() })
            .ToDictionaryAsync(x => x.ReviewerId, x => x.Count, ct);
        var userIds = reviewers.Values.Where(r => r.Researcher!.UserId != null)
            .Select(r => r.Researcher!.UserId!.Value).ToList();
        var withRole = await userDirectory.GetUserIdsInRoleAsync(userIds, Roles.Reviewer, ct);

        foreach (var id in ids)
        {
            var reviewer = reviewers[id];
            var person = reviewer.Researcher!;
            if (!reviewer.IsActive || person.UserId is not { } userId || !withRole.Contains(userId))
            {
                throw Invalid("ReviewerIds", $"Reviewer {id} is inactive or has no account with {Roles.Reviewer}.");
            }

            var conflict = memberIds.Contains(person.ResearcherId) ? "is a member of the proposal"
                : FacultyRoot.Of(person.OrgId, units) == piFaculty ? "is in the same faculty or institute as the PI"
                : declared.Contains(id) ? "has declared a conflict of interest"
                : null;
            if (conflict is not null)
            {
                throw new BusinessRuleException(ErrorCodes.ReviewerCoiDetected,
                    $"Reviewer {id} {conflict} (proposal {proposalId}).");
            }

            if (thisRound.Contains(id))
            {
                throw Invalid("ReviewerIds", $"Reviewer {id} was already assigned in this round.");
            }

            if (open.GetValueOrDefault(id) >= reviewer.MaxQuota)
            {
                throw new BusinessRuleException(ErrorCodes.ReviewerQuota,
                    $"Reviewer {id} already has {reviewer.MaxQuota} open reviews (max_quota).");
            }
        }
    }

    // ---- reading ----

    public async Task<PagedResult<ReviewSummaryResponse>> ListAsync(ReviewListQuery query, CancellationToken ct)
    {
        var reviews = VisibleReviews();

        if (EnumText.TryParse<ReviewStatus>(query.Status, out var status))
        {
            reviews = reviews.Where(r => r.Status == status);
        }

        if (query.ProposalId is { } proposalId)
        {
            reviews = reviews.Where(r => r.ProposalId == proposalId);
        }

        if (query.RoundNo is { } round)
        {
            reviews = reviews.Where(r => r.RoundNo == round);
        }

        if (!string.IsNullOrWhiteSpace(query.Search))
        {
            var term = query.Search.Trim();
            reviews = reviews.Where(r => r.Proposal!.Title.Contains(term));
        }

        var ordered = (query.SortBy?.ToLowerInvariant(), query.Descending) switch
        {
            ("assignedat", false) => reviews.OrderBy(r => r.AssignedAt).ThenBy(r => r.ReviewId),
            ("assignedat", true) => reviews.OrderByDescending(r => r.AssignedAt).ThenBy(r => r.ReviewId),
            ("duedate", false) => reviews.OrderBy(r => r.DueDate).ThenBy(r => r.ReviewId),
            ("duedate", true) => reviews.OrderByDescending(r => r.DueDate).ThenBy(r => r.ReviewId),
            ("status", false) => reviews.OrderBy(r => r.Status).ThenBy(r => r.ReviewId),
            ("status", true) => reviews.OrderByDescending(r => r.Status).ThenBy(r => r.ReviewId),
            ("totalscore", false) => reviews.OrderBy(r => r.TotalScore).ThenBy(r => r.ReviewId),
            ("totalscore", true) => reviews.OrderByDescending(r => r.TotalScore).ThenBy(r => r.ReviewId),
            (_, true) => reviews.OrderByDescending(r => r.ReviewId),
            _ => reviews.OrderBy(r => r.ReviewId),
        };

        var page = await Rows(ordered).ToPagedResultAsync(query, ct);
        return PagedResult<ReviewSummaryResponse>.Create(
            page.Items.Select(ToSummary).ToList(), page.Page, page.PageSize, page.TotalCount);
    }

    public async Task<ReviewDetailResponse> GetAsync(int reviewId, CancellationToken ct)
    {
        if (!await db.Reviews.AnyAsync(r => r.ReviewId == reviewId, ct))
        {
            throw new NotFoundException("Review", reviewId);
        }

        if (!await VisibleReviews().AnyAsync(r => r.ReviewId == reviewId, ct))
        {
            throw new ForbiddenException($"Review {reviewId} is outside your scope.");
        }

        return await LoadDetailAsync(reviewId, ct);
    }

    /// <summary>
    /// SRS 4.4: RO all; Reviewer own; Committee own calls except proposals they are a member of; PI the submitted
    /// reviews of their own proposals once the committee has decided that round.
    /// </summary>
    private IQueryable<Review> VisibleReviews()
    {
        var reviews = db.Reviews.AsNoTracking();
        if (user.IsInRole(Roles.ResearchOffice))
        {
            return reviews;
        }

        var userId = user.UserId;
        var reviewer = user.IsInRole(Roles.Reviewer);
        var committee = user.IsInRole(Roles.Committee);
        var pi = user.IsInRole(Roles.PrincipalInvestigator);

        return reviews.Where(r =>
            (reviewer && r.Reviewer!.Researcher!.UserId == userId)
            || (committee && r.Proposal!.Call!.Committee.Any(c => c.UserId == userId)
                          && !r.Proposal.Members.Any(m => m.Researcher!.UserId == userId))
            || (pi && r.Status == ReviewStatus.Submitted
                   && r.Proposal!.Members.Any(m => m.IsPi && m.Researcher!.UserId == userId)
                   && db.Decisions.Any(d => d.ProposalId == r.ProposalId && d.RoundNo == r.RoundNo)));
    }

    private sealed class ReviewRow
    {
        public int ReviewId { get; init; }
        public int ProposalId { get; init; }
        public required string ProposalTitle { get; init; }
        public required string CallCode { get; init; }
        public int RoundNo { get; init; }
        public int ReviewerId { get; init; }
        public required string ReviewerName { get; init; }
        public int? ReviewerUserId { get; init; }
        public bool OnCommittee { get; init; }
        public ReviewStatus Status { get; init; }
        public DateTime AssignedAt { get; init; }
        public DateOnly? DueDate { get; init; }
        public DateTime? CoiConfirmedAt { get; init; }
        public DateTime? SubmittedAt { get; init; }
        public decimal? TotalScore { get; init; }
        public Recommendation? Recommendation { get; init; }
    }

    private IQueryable<ReviewRow> Rows(IQueryable<Review> reviews)
    {
        var userId = user.UserId;
        var committee = user.IsInRole(Roles.Committee);
        return reviews.Select(r => new ReviewRow
        {
            ReviewId = r.ReviewId,
            ProposalId = r.ProposalId,
            ProposalTitle = r.Proposal!.Title,
            CallCode = r.Proposal.Call!.Code,
            RoundNo = r.RoundNo,
            ReviewerId = r.ReviewerId,
            ReviewerName = r.Reviewer!.Researcher!.FullName,
            ReviewerUserId = r.Reviewer.Researcher.UserId,
            OnCommittee = committee && r.Proposal.Call.Committee.Any(c => c.UserId == userId)
                          && !r.Proposal.Members.Any(m => m.Researcher!.UserId == userId),
            Status = r.Status,
            AssignedAt = r.AssignedAt,
            DueDate = r.DueDate,
            CoiConfirmedAt = r.CoiConfirmedAt,
            SubmittedAt = r.SubmittedAt,
            TotalScore = r.TotalScore,
            Recommendation = r.Recommendation,
        });
    }

    private bool IsOwn(ReviewRow row) => user.IsInRole(Roles.Reviewer) && row.ReviewerUserId == user.UserId;

    /// <summary>Blind review: anyone who sees a row only as the PI gets no reviewer identity (SRS 4.4).</summary>
    private ReviewSummaryResponse ToSummary(ReviewRow row)
    {
        var named = user.IsInRole(Roles.ResearchOffice) || row.OnCommittee || IsOwn(row);
        return new ReviewSummaryResponse(
            row.ReviewId, row.ProposalId, row.ProposalTitle, row.CallCode, row.RoundNo,
            named ? row.ReviewerId : null, named ? row.ReviewerName : null,
            EnumText.ToApi(row.Status), row.AssignedAt, row.DueDate, row.CoiConfirmedAt, row.SubmittedAt, row.TotalScore,
            // The recommendation of a draft belongs to its reviewer only, like its scores and comments.
            row.Recommendation is { } value && (row.Status == ReviewStatus.Submitted || IsOwn(row))
                ? EnumText.ToApi(value)
                : null);
    }

    /// <summary>Call only after the caller's right to this review has been checked.</summary>
    private async Task<ReviewDetailResponse> LoadDetailAsync(int reviewId, CancellationToken ct)
    {
        var row = await Rows(db.Reviews.AsNoTracking().Where(r => r.ReviewId == reviewId)).SingleAsync(ct);
        var more = await db.Reviews.AsNoTracking()
            .Where(r => r.ReviewId == reviewId)
            .Select(r => new
            {
                r.Proposal!.CallId,
                r.Proposal.ResearchField,
                OrgCode = r.Proposal.Organisation!.Code,
                PiName = r.Proposal.Members.Where(m => m.IsPi).Select(m => m.Researcher!.FullName).FirstOrDefault(),
                r.Comments,
                r.DeclineReason,
                r.DeclineNote,
            })
            .SingleAsync(ct);

        // A draft is only the reviewer's until it is submitted.
        var showContent = row.Status == ReviewStatus.Submitted || IsOwn(row);
        var scores = await db.ReviewScores.AsNoTracking()
            .Where(s => s.ReviewId == reviewId && showContent)
            .ToDictionaryAsync(s => s.CriterionId, ct);
        var criteria = await db.Criteria.AsNoTracking().Where(c => c.CallId == more.CallId)
            .OrderBy(c => c.CriterionId).ToListAsync(ct);

        return new ReviewDetailResponse(
            ToSummary(row),
            EnumText.ToApi(more.ResearchField),
            more.PiName,
            more.OrgCode,
            showContent ? more.Comments : null,
            more.DeclineReason is { } reason ? EnumText.ToApi(reason) : null,
            more.DeclineNote,
            criteria.Select(c => new ReviewCriterionResponse(
                c.CriterionId, c.Name, c.Description, c.WeightPercent, c.MaxScore,
                scores.GetValueOrDefault(c.CriterionId)?.Score,
                scores.GetValueOrDefault(c.CriterionId)?.Comment)).ToList());
    }

    // ---- the reviewer's actions ----

    public async Task<ReviewDetailResponse> AcceptAsync(int reviewId, CancellationToken ct)
    {
        var review = await FindOwnOpenAsync(reviewId, ct);
        if (review.CoiConfirmedAt is not null)
        {
            throw new StateTransitionException($"No conflict of interest is already confirmed for review {reviewId}.");
        }

        review.CoiConfirmedAt = clock.GetUtcNow().UtcDateTime; // the status stays ASSIGNED (SRS 2.2)
        await db.SaveChangesAsync(ct);
        return await LoadDetailAsync(reviewId, ct);
    }

    public async Task<ReviewDetailResponse> SaveScoresAsync(int reviewId, SaveScoresRequest request, CancellationToken ct)
    {
        var review = await FindOwnOpenAsync(reviewId, ct);
        EnsureCoiConfirmed(review);

        var maximums = await db.Criteria.Where(c => c.CallId == review.Proposal!.CallId)
            .ToDictionaryAsync(c => c.CriterionId, c => c.MaxScore, ct);
        foreach (var item in request.Scores)
        {
            if (!maximums.TryGetValue(item.CriterionId, out var maximum))
            {
                throw Invalid("Scores", $"Criterion {item.CriterionId} does not belong to the call of this proposal.");
            }

            if (item.Score > maximum)
            {
                throw Invalid("Scores", $"Criterion {item.CriterionId} accepts at most {maximum:0.##} points.");
            }
        }

        var existing = await db.ReviewScores.Where(s => s.ReviewId == reviewId).ToDictionaryAsync(s => s.CriterionId, ct);
        db.ReviewScores.RemoveRange(existing.Values.Where(s => request.Scores.All(x => x.CriterionId != s.CriterionId)));
        foreach (var item in request.Scores)
        {
            if (!existing.TryGetValue(item.CriterionId, out var score))
            {
                score = new ReviewScore { ReviewId = reviewId, CriterionId = item.CriterionId };
                db.ReviewScores.Add(score);
            }

            score.Score = item.Score;
            score.Comment = Clean(item.Comment);
        }

        review.Comments = Clean(request.Comments);
        review.Recommendation = EnumText.TryParse<Recommendation>(request.Recommendation, out var value) ? value : null;
        await db.SaveChangesAsync(ct);
        return await LoadDetailAsync(reviewId, ct);
    }

    public async Task<ReviewDetailResponse> SubmitAsync(int reviewId, CancellationToken ct)
    {
        var review = await FindOwnOpenAsync(reviewId, ct);
        EnsureCoiConfirmed(review);

        var criteria = await db.Criteria.AsNoTracking().Where(c => c.CallId == review.Proposal!.CallId).ToListAsync(ct);
        var scores = await db.ReviewScores.AsNoTracking().Where(s => s.ReviewId == reviewId)
            .ToDictionaryAsync(s => s.CriterionId, s => s.Score, ct);

        var missing = new List<ValidationFailure>();
        if (criteria.Any(c => !scores.ContainsKey(c.CriterionId)))
        {
            missing.Add(new ValidationFailure("Scores", "Every criterion of the call needs a score."));
        }

        if (review.Recommendation is null)
        {
            missing.Add(new ValidationFailure("Recommendation", "Choose FUND, REVISE or REJECT."));
        }

        if (string.IsNullOrWhiteSpace(review.Comments))
        {
            missing.Add(new ValidationFailure("Comments", "Write a comment on the proposal."));
        }

        if (missing.Count > 0)
        {
            throw new ValidationException(missing);
        }

        review.TotalScore = ReviewScoring.Total(
            criteria.Select(c => (scores[c.CriterionId], c.MaxScore, c.WeightPercent)));
        review.SubmittedAt = clock.GetUtcNow().UtcDateTime;
        history.Record<ReviewStatus>(WorkflowEntityType.Review, reviewId, review.Status, ReviewStatus.Submitted);
        review.Status = ReviewStatus.Submitted;
        await db.SaveChangesAsync(ct);
        return await LoadDetailAsync(reviewId, ct);
    }

    public async Task<ReviewDetailResponse> DeclineAsync(int reviewId, DeclineReviewRequest request, CancellationToken ct)
    {
        var review = await FindOwnOpenAsync(reviewId, ct);
        if (!EnumText.TryParse<DeclineReason>(request.Reason, out var reason))
        {
            throw Invalid("Reason", "'Reason' must be COI or OTHER.");
        }

        history.Record<ReviewStatus>(WorkflowEntityType.Review, reviewId, review.Status, ReviewStatus.Declined);
        review.Status = ReviewStatus.Declined;
        review.DeclineReason = reason;
        review.DeclineNote = Clean(request.Note);

        // Blocks this reviewer for this proposal in every later round (BR-01 (3)).
        if (reason == DeclineReason.Coi
            && !await db.CoiDeclarations.AnyAsync(
                c => c.ReviewerId == review.ReviewerId && c.ProposalId == review.ProposalId, ct))
        {
            db.CoiDeclarations.Add(new CoiDeclaration
            {
                ReviewerId = review.ReviewerId,
                ProposalId = review.ProposalId,
                Reason = review.DeclineNote,
                DeclaredAt = clock.GetUtcNow().UtcDateTime,
            });
        }

        await db.SaveChangesAsync(ct);
        return await LoadDetailAsync(reviewId, ct);
    }

    /// <summary>The caller's own review that is still ASSIGNED, on a proposal that is still under review.</summary>
    private async Task<Review> FindOwnOpenAsync(int reviewId, CancellationToken ct)
    {
        var review = await db.Reviews.Include(r => r.Proposal).SingleOrDefaultAsync(r => r.ReviewId == reviewId, ct)
            ?? throw new NotFoundException("Review", reviewId);
        await access.EnsureAssignedReviewerAsync(reviewId, ct);

        if (review.Status != ReviewStatus.Assigned || review.Proposal!.Status != ProposalStatus.UnderReview)
        {
            throw new StateTransitionException(
                $"Review {reviewId} is {EnumText.ToApi(review.Status)} and its proposal is {EnumText.ToApi(review.Proposal!.Status)}; "
                + "only an ASSIGNED review of a proposal UNDER_REVIEW can be changed.");
        }

        return review;
    }

    private static void EnsureCoiConfirmed(Review review)
    {
        if (review.CoiConfirmedAt is null)
        {
            throw new StateTransitionException(
                "Confirm that you have no conflict of interest first.", ErrorCodes.CoiNotConfirmed);
        }
    }

    private static string? Clean(string? text) => string.IsNullOrWhiteSpace(text) ? null : text.Trim();

    private static ValidationException Invalid(string property, string message) =>
        new([new ValidationFailure(property, message)]);
}
