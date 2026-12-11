using System.Net;
using System.Net.Http.Json;
using Microsoft.EntityFrameworkCore;
using Rpms.Contracts.Common;
using Rpms.Contracts.Decisions;
using Rpms.Contracts.Reviews;
using Rpms.Domain;
using Rpms.Domain.Calls;
using Rpms.Domain.Decisions;
using Rpms.Domain.Enums;
using Rpms.Domain.Proposals;
using Rpms.Tests.Infrastructure;
using static Rpms.Tests.Reviews.ModuleBWorld;

namespace Rpms.Tests.Reviews;

/// <summary>Peer review (SRS 7.2, 2.2, 4.4; BR-01, BR-07, BR-08; TC-07, 08, 20, 23, 25, 26).</summary>
public class ReviewsEndpointsTests(RpmsApiFactory factory) : IClassFixture<RpmsApiFactory>
{
    private readonly ModuleBWorld _world = new(factory);

    private sealed record Setup(
        Account Office, Account Pi, Account First, Account Second, Account Committee,
        int PiFaculty, int CallId, int[] Criteria, int ProposalId);

    /// <summary>A SUBMITTED proposal and two reviewers from two other faculties.</summary>
    private async Task<Setup> SetupAsync(ProposalStatus status = ProposalStatus.Submitted)
    {
        var piFaculty = await _world.UnitAsync();
        var office = await _world.AccountAsync(Roles.ResearchOffice);
        var pi = await _world.AccountAsync(Roles.PrincipalInvestigator, piFaculty);
        var first = await _world.ReviewerAsync(await _world.UnitAsync());
        var second = await _world.ReviewerAsync(await _world.UnitAsync(OrgType.Institute));
        var committee = await _world.AccountAsync(Roles.Committee);
        var (callId, criteria) = await _world.CallAsync(committee.UserId);
        var proposalId = await _world.ProposalAsync(callId, piFaculty, pi.ResearcherId, status);
        return new Setup(office, pi, first, second, committee, piFaculty, callId, criteria, proposalId);
    }

    private static Task<HttpResponseMessage> AssignAsync(Account office, int proposalId, params int[] reviewerIds) =>
        office.Client.PostAsJsonAsync($"/api/v1/proposals/{proposalId}/reviewers", new AssignReviewersRequest(reviewerIds));

    /// <summary>Assigns both reviewers and returns the id of each review.</summary>
    private static async Task<(int First, int Second)> AssignBothAsync(Setup s)
    {
        var reviews = await ReadAsync<List<ReviewSummaryResponse>>(
            await AssignAsync(s.Office, s.ProposalId, s.First.ReviewerId, s.Second.ReviewerId), HttpStatusCode.Created);
        return (reviews.Single(r => r.ReviewerId == s.First.ReviewerId).ReviewId,
            reviews.Single(r => r.ReviewerId == s.Second.ReviewerId).ReviewId);
    }

    private static Task<HttpResponseMessage> AcceptAsync(Account account, int reviewId) =>
        account.Client.PostAsync($"/api/v1/reviews/{reviewId}/accept", null);

    private static Task<HttpResponseMessage> SubmitAsync(Account account, int reviewId) =>
        account.Client.PostAsync($"/api/v1/reviews/{reviewId}/submit", null);

    private static Task<HttpResponseMessage> DeclineAsync(Account account, int reviewId, string reason) =>
        account.Client.PostAsJsonAsync($"/api/v1/reviews/{reviewId}/decline", new DeclineReviewRequest(reason, "note"));

    private static Task<HttpResponseMessage> SaveAsync(
        Account account, int reviewId, SaveScoresRequest request) =>
        account.Client.PutAsJsonAsync($"/api/v1/reviews/{reviewId}/scores", request);

    private static SaveScoresRequest Draft(int[] criteria, params decimal[] scores) => new(
        scores.Select((score, i) => new CriterionScoreRequest(criteria[i], score)).ToList(), "Test comment", "FUND");

    // ---- assignment ----

    [Fact]
    public async Task First_assignment_creates_reviews_and_moves_the_proposal_under_review()
    {
        var s = await SetupAsync();

        var response = await AssignAsync(s.Office, s.ProposalId, s.First.ReviewerId, s.Second.ReviewerId);

        var reviews = await ReadAsync<List<ReviewSummaryResponse>>(response, HttpStatusCode.Created);
        Assert.NotNull(response.Headers.Location);
        Assert.All(reviews, r => Assert.Equal(("ASSIGNED", 1), (r.Status, r.RoundNo)));
        Assert.Equal(ProposalStatus.UnderReview, await _world.ProposalStatusAsync(s.ProposalId));
        Assert.Equal(["UNDER_REVIEW"], await _world.HistoryAsync(WorkflowEntityType.Proposal, s.ProposalId));
        Assert.Equal(["ASSIGNED"], await _world.HistoryAsync(WorkflowEntityType.Review, reviews[0].ReviewId));
    }

    [Fact]
    public async Task One_reviewer_is_not_enough_for_the_first_assignment() // TC-08
    {
        var s = await SetupAsync();

        await AssertProblemAsync(await AssignAsync(s.Office, s.ProposalId, s.First.ReviewerId),
            HttpStatusCode.UnprocessableEntity, ErrorCodes.MinReviewers);

        Assert.Equal(ProposalStatus.Submitted, await _world.ProposalStatusAsync(s.ProposalId));
        Assert.Equal(0, await _world.ReviewCountAsync(s.ProposalId));
    }

    [Theory]
    [InlineData("same unit")] // TC-07
    [InlineData("another department of the same faculty")] // TC-23
    [InlineData("member of the proposal")]
    public async Task A_conflicted_reviewer_rejects_the_whole_list(string conflict)
    {
        var s = await SetupAsync();
        var unit = conflict switch
        {
            "same unit" => s.PiFaculty,
            "another department of the same faculty" => await _world.UnitAsync(OrgType.Lab, s.PiFaculty),
            _ => await _world.UnitAsync(),
        };
        var conflicted = await _world.ReviewerAsync(unit);
        if (conflict == "member of the proposal")
        {
            await _world.DbAsync(db =>
            {
                db.ProposalMembers.Add(new ProposalMember { ProposalId = s.ProposalId, ResearcherId = conflicted.ResearcherId });
                return db.SaveChangesAsync();
            });
        }

        await AssertProblemAsync(await AssignAsync(s.Office, s.ProposalId, s.First.ReviewerId, conflicted.ReviewerId),
            HttpStatusCode.UnprocessableEntity, ErrorCodes.ReviewerCoiDetected);

        Assert.Equal(ProposalStatus.Submitted, await _world.ProposalStatusAsync(s.ProposalId));
        Assert.Equal(0, await _world.ReviewCountAsync(s.ProposalId));
    }

    [Fact]
    public async Task A_reviewer_at_max_quota_is_refused()
    {
        var s = await SetupAsync();
        var busy = await _world.ReviewerAsync(await _world.UnitAsync(), maxQuota: 1);
        await ReadAsync<List<ReviewSummaryResponse>>(
            await AssignAsync(s.Office, s.ProposalId, s.First.ReviewerId, busy.ReviewerId), HttpStatusCode.Created);
        var other = await _world.ProposalAsync(s.CallId, s.PiFaculty, s.Pi.ResearcherId);

        await AssertProblemAsync(await AssignAsync(s.Office, other, s.Second.ReviewerId, busy.ReviewerId),
            HttpStatusCode.UnprocessableEntity, ErrorCodes.ReviewerQuota);
        Assert.Equal(0, await _world.ReviewCountAsync(other));
    }

    [Fact]
    public async Task While_under_review_replacements_are_added_one_at_a_time_and_only_once()
    {
        var s = await SetupAsync();
        await AssignBothAsync(s);
        var third = await _world.ReviewerAsync(await _world.UnitAsync());
        var fourth = await _world.ReviewerAsync(await _world.UnitAsync());

        await AssertValidationAsync(
            await AssignAsync(s.Office, s.ProposalId, third.ReviewerId, fourth.ReviewerId), "reviewerIds");
        await AssertValidationAsync(await AssignAsync(s.Office, s.ProposalId, s.First.ReviewerId), "reviewerIds");
        await ReadAsync<List<ReviewSummaryResponse>>(
            await AssignAsync(s.Office, s.ProposalId, third.ReviewerId), HttpStatusCode.Created);

        Assert.Equal(3, await _world.ReviewCountAsync(s.ProposalId));
    }

    [Fact]
    public async Task Assignment_checks_role_status_and_existence()
    {
        var s = await SetupAsync(ProposalStatus.Draft);

        var asPi = await AssignAsync(s.Pi, s.ProposalId, s.First.ReviewerId, s.Second.ReviewerId);
        Assert.Equal(HttpStatusCode.Forbidden, asPi.StatusCode);
        await AssertProblemAsync(await AssignAsync(s.Office, s.ProposalId, s.First.ReviewerId, s.Second.ReviewerId),
            HttpStatusCode.Conflict, ErrorCodes.InvalidStateTransition);
        await AssertProblemAsync(await AssignAsync(s.Office, int.MaxValue, s.First.ReviewerId, s.Second.ReviewerId),
            HttpStatusCode.NotFound, ErrorCodes.NotFound);
        await AssertValidationAsync(await AssignAsync(s.Office, s.ProposalId), "reviewerIds");

        var submitted = await _world.ProposalAsync(s.CallId, s.PiFaculty, s.Pi.ResearcherId);
        await AssertValidationAsync(await AssignAsync(s.Office, submitted, s.First.ReviewerId, int.MaxValue), "reviewerIds");
    }

    [Fact]
    public async Task Coi_uses_the_current_unit_of_the_pi() // BR-01 (2)
    {
        var s = await SetupAsync();
        var newFaculty = await _world.UnitAsync();
        await _world.DbAsync(db => db.Researchers.Where(r => r.ResearcherId == s.Pi.ResearcherId)
            .ExecuteUpdateAsync(u => u.SetProperty(r => r.OrgId, newFaculty)));
        var colleague = await _world.ReviewerAsync(newFaculty);

        await AssertProblemAsync(await AssignAsync(s.Office, s.ProposalId, s.First.ReviewerId, colleague.ReviewerId),
            HttpStatusCode.UnprocessableEntity, ErrorCodes.ReviewerCoiDetected);
        Assert.Equal(0, await _world.ReviewCountAsync(s.ProposalId));
    }

    [Fact]
    public async Task Assignments_made_at_the_same_moment_cannot_exceed_max_quota() // BR-07
    {
        var s = await SetupAsync();
        var busy = await _world.ReviewerAsync(await _world.UnitAsync(), maxQuota: 1);
        var proposals = new List<int>();
        for (var i = 0; i < 6; i++)
        {
            proposals.Add(await _world.ProposalAsync(
                s.CallId, s.PiFaculty, s.Pi.ResearcherId, ProposalStatus.UnderReview));
        }

        var responses = await Task.WhenAll(proposals.Select(id => AssignAsync(s.Office, id, busy.ReviewerId)));

        Assert.Single(responses, r => r.StatusCode == HttpStatusCode.Created);
        foreach (var refused in responses.Where(r => r.StatusCode != HttpStatusCode.Created))
        {
            await AssertProblemAsync(refused, HttpStatusCode.UnprocessableEntity, ErrorCodes.ReviewerQuota);
        }

        Assert.Equal(1, await _world.DbAsync(db => db.Reviews.CountAsync(r => r.ReviewerId == busy.ReviewerId)));
    }

    // ---- the reviewer ----

    [Fact]
    public async Task Scores_need_the_coi_confirmation_first() // TC-25
    {
        var s = await SetupAsync();
        var (review, _) = await AssignBothAsync(s);

        await AssertProblemAsync(await SaveAsync(s.First, review, Draft(s.Criteria, 8, 7, 4)),
            HttpStatusCode.Conflict, ErrorCodes.CoiNotConfirmed);
        await AssertProblemAsync(await SubmitAsync(s.First, review), HttpStatusCode.Conflict, ErrorCodes.CoiNotConfirmed);
        // The full proposal stays closed until the confirmation (SRS 4.4).
        var proposalUrl = $"/api/v1/proposals/{s.ProposalId}";
        Assert.Equal(HttpStatusCode.Forbidden, (await s.First.Client.GetAsync(proposalUrl)).StatusCode);

        var accepted = await ReadAsync<ReviewDetailResponse>(await AcceptAsync(s.First, review));

        Assert.NotNull(accepted.Review.CoiConfirmedAt);
        Assert.Equal("ASSIGNED", accepted.Review.Status);
        Assert.Equal(3, accepted.Criteria.Count);
        Assert.Equal(HttpStatusCode.OK, (await s.First.Client.GetAsync(proposalUrl)).StatusCode);
        await AssertProblemAsync(await AcceptAsync(s.First, review),
            HttpStatusCode.Conflict, ErrorCodes.InvalidStateTransition);
    }

    [Fact]
    public async Task A_draft_is_validated_and_submission_computes_the_total_score()
    {
        var s = await SetupAsync();
        var (review, _) = await AssignBothAsync(s);
        await ReadAsync<ReviewDetailResponse>(await AcceptAsync(s.First, review));

        await AssertValidationAsync(await SaveAsync(s.First, review, Draft(s.Criteria, 11)), "scores");
        await AssertValidationAsync(await SaveAsync(s.First, review, Draft([int.MaxValue], 1)), "scores");
        await ReadAsync<ReviewDetailResponse>(await SaveAsync(
            s.First, review, new SaveScoresRequest([new CriterionScoreRequest(s.Criteria[0], 5)])));
        await AssertValidationAsync(await SubmitAsync(s.First, review), "recommendation");

        // The office sees that the review exists, but not the draft.
        var seenByOffice = await ReadAsync<ReviewDetailResponse>(await s.Office.Client.GetAsync($"/api/v1/reviews/{review}"));
        Assert.All(seenByOffice.Criteria, c => Assert.Null(c.Score));
        await ReadAsync<ReviewDetailResponse>(await SaveAsync(s.First, review, Draft(s.Criteria, 5)));
        var draftForOffice = await ReadAsync<ReviewDetailResponse>(await s.Office.Client.GetAsync($"/api/v1/reviews/{review}"));
        Assert.Null(draftForOffice.Review.Recommendation);

        await ReadAsync<ReviewDetailResponse>(await SaveAsync(s.First, review, Draft(s.Criteria, 8, 7, 4)));
        var submitted = await ReadAsync<ReviewDetailResponse>(await SubmitAsync(s.First, review));

        Assert.Equal(76.50m, submitted.Review.TotalScore); // SRS 6.3 example
        Assert.Equal("SUBMITTED", submitted.Review.Status);
        Assert.NotNull(submitted.Review.SubmittedAt);
        Assert.Equal(["ASSIGNED", "SUBMITTED"], await _world.HistoryAsync(WorkflowEntityType.Review, review));
        await AssertProblemAsync(await SaveAsync(s.First, review, Draft(s.Criteria, 1, 1, 1)),
            HttpStatusCode.Conflict, ErrorCodes.InvalidStateTransition);
    }

    [Fact]
    public async Task A_reviewer_sees_and_changes_only_their_own_reviews() // TC-20
    {
        var s = await SetupAsync();
        var (mine, theirs) = await AssignBothAsync(s);

        await AssertProblemAsync(await s.First.Client.GetAsync($"/api/v1/reviews/{theirs}"),
            HttpStatusCode.Forbidden, ErrorCodes.ForbiddenResource);
        await AssertProblemAsync(await AcceptAsync(s.First, theirs), HttpStatusCode.Forbidden, ErrorCodes.ForbiddenResource);
        await AssertProblemAsync(await s.First.Client.GetAsync($"/api/v1/reviews/{int.MaxValue}"),
            HttpStatusCode.NotFound, ErrorCodes.NotFound);
        var list = await ReadAsync<PagedResult<ReviewSummaryResponse>>(
            await s.First.Client.GetAsync($"/api/v1/reviews?proposalId={s.ProposalId}"));
        Assert.Equal(mine, Assert.Single(list.Items).ReviewId);

        Assert.Equal(HttpStatusCode.Forbidden, (await AcceptAsync(s.Office, mine)).StatusCode);
        var researcher = await _world.AccountAsync(Roles.Researcher);
        Assert.Equal(HttpStatusCode.Forbidden, (await researcher.Client.GetAsync("/api/v1/reviews")).StatusCode);
    }

    [Fact]
    public async Task Declining_for_coi_blocks_the_reviewer_in_later_rounds() // TC-26
    {
        var s = await SetupAsync();
        var (review, other) = await AssignBothAsync(s);

        var declined = await ReadAsync<ReviewDetailResponse>(await DeclineAsync(s.First, review, "COI"));
        await ReadAsync<ReviewDetailResponse>(await DeclineAsync(s.Second, other, "OTHER"));

        Assert.Equal(("DECLINED", "COI"), (declined.Review.Status, declined.DeclineReason));
        var declarations = await _world.DbAsync(db => db.CoiDeclarations
            .Where(c => c.ProposalId == s.ProposalId).Select(c => c.ReviewerId).ToListAsync());
        Assert.Equal([s.First.ReviewerId], declarations);
        Assert.Equal(["ASSIGNED", "DECLINED"], await _world.HistoryAsync(WorkflowEntityType.Review, review));
        await AssertProblemAsync(await AcceptAsync(s.First, review),
            HttpStatusCode.Conflict, ErrorCodes.InvalidStateTransition);

        // The next round: the proposal was revised and resubmitted.
        await _world.DbAsync(db => db.Proposals.Where(p => p.ProposalId == s.ProposalId).ExecuteUpdateAsync(u => u
            .SetProperty(p => p.Status, ProposalStatus.Submitted).SetProperty(p => p.RoundNo, 2)));

        await AssertProblemAsync(await AssignAsync(s.Office, s.ProposalId, s.First.ReviewerId, s.Second.ReviewerId),
            HttpStatusCode.UnprocessableEntity, ErrorCodes.ReviewerCoiDetected);
    }

    [Fact]
    public async Task The_pi_sees_anonymous_reviews_only_after_the_decision()
    {
        var s = await SetupAsync();
        var (review, _) = await AssignBothAsync(s);
        await ReadAsync<ReviewDetailResponse>(await AcceptAsync(s.First, review));
        await ReadAsync<ReviewDetailResponse>(await SaveAsync(s.First, review, Draft(s.Criteria, 8, 7, 4)));
        await ReadAsync<ReviewDetailResponse>(await SubmitAsync(s.First, review));
        var url = $"/api/v1/reviews/{review}";
        var otherCommittee = await _world.AccountAsync(Roles.Committee);

        Assert.Equal(HttpStatusCode.Forbidden, (await s.Pi.Client.GetAsync(url)).StatusCode);
        var forCommittee = await ReadAsync<ReviewDetailResponse>(await s.Committee.Client.GetAsync(url));
        Assert.Equal(s.First.ReviewerId, forCommittee.Review.ReviewerId);
        Assert.Equal(HttpStatusCode.Forbidden, (await otherCommittee.Client.GetAsync(url)).StatusCode);

        await _world.DbAsync(db =>
        {
            db.Decisions.Add(new Decision
            {
                ProposalId = s.ProposalId, RoundNo = 1, CommitteeUserId = s.Committee.UserId,
                Outcome = DecisionOutcome.Rejected, DecidedAt = DateTime.UtcNow,
            });
            return db.SaveChangesAsync();
        });

        var forPi = await ReadAsync<ReviewDetailResponse>(await s.Pi.Client.GetAsync(url));
        Assert.Null(forPi.Review.ReviewerId);
        Assert.Null(forPi.Review.ReviewerName);
        Assert.Equal(76.50m, forPi.Review.TotalScore);
        Assert.Equal("Test comment", forPi.Comments);
        var list = await ReadAsync<PagedResult<ReviewSummaryResponse>>(await s.Pi.Client.GetAsync("/api/v1/reviews"));
        Assert.Equal(review, Assert.Single(list.Items).ReviewId); // the unsubmitted review stays hidden
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task A_proposal_member_on_the_committee_gets_no_committee_view(bool isPi) // SRS 4.4, blind review
    {
        var s = await SetupAsync();
        var member = await _world.AccountAsync(
            Roles.PrincipalInvestigator, s.PiFaculty, secondRole: Roles.Committee);
        await _world.DbAsync(async db =>
        {
            db.CallCommittees.Add(new CallCommittee { CallId = s.CallId, UserId = member.UserId });
            if (isPi)
            {
                await db.ProposalMembers.Where(m => m.ProposalId == s.ProposalId).ExecuteDeleteAsync();
            }

            db.ProposalMembers.Add(new ProposalMember
            {
                ProposalId = s.ProposalId, ResearcherId = member.ResearcherId, IsPi = isPi,
            });
            return await db.SaveChangesAsync();
        });
        var (review, _) = await AssignBothAsync(s);
        await ReadAsync<ReviewDetailResponse>(await AcceptAsync(s.First, review));
        await ReadAsync<ReviewDetailResponse>(await SaveAsync(s.First, review, Draft(s.Criteria, 8, 7, 4)));
        await ReadAsync<ReviewDetailResponse>(await SubmitAsync(s.First, review));
        var url = $"/api/v1/reviews/{review}";
        var decisionsUrl = $"/api/v1/proposals/{s.ProposalId}/decisions";

        Assert.Equal(HttpStatusCode.Forbidden, (await member.Client.GetAsync(url)).StatusCode);
        var list = await ReadAsync<PagedResult<ReviewSummaryResponse>>(
            await member.Client.GetAsync($"/api/v1/reviews?proposalId={s.ProposalId}"));
        Assert.Empty(list.Items);
        var decisions = await member.Client.GetAsync(decisionsUrl);
        if (!isPi)
        {
            Assert.Equal(HttpStatusCode.Forbidden, decisions.StatusCode);
            return;
        }

        Assert.Empty((await ReadAsync<ProposalDecisionsResponse>(decisions)).Rounds);

        await _world.DbAsync(db =>
        {
            db.Decisions.Add(new Decision
            {
                ProposalId = s.ProposalId, RoundNo = 1, CommitteeUserId = s.Committee.UserId,
                Outcome = DecisionOutcome.Rejected, DecidedAt = DateTime.UtcNow,
            });
            return db.SaveChangesAsync();
        });

        var detail = await ReadAsync<ReviewDetailResponse>(await member.Client.GetAsync(url));
        Assert.True(detail.Review.ReviewerId is null && detail.Review.ReviewerName is null);
        var round = Assert.Single(
            (await ReadAsync<ProposalDecisionsResponse>(await member.Client.GetAsync(decisionsUrl))).Rounds);
        Assert.All(round.Reviews, r => Assert.True(r.ReviewerId is null && r.ReviewerName is null));
    }
}
