using System.Net;
using System.Net.Http.Json;
using Microsoft.EntityFrameworkCore;
using Rpms.Contracts.Common;
using Rpms.Contracts.Decisions;
using Rpms.Contracts.Projects;
using Rpms.Domain;
using Rpms.Domain.Enums;
using Rpms.Domain.Proposals;
using Rpms.Domain.Reviews;
using Rpms.Tests.Infrastructure;
using static Rpms.Tests.Reviews.ModuleBWorld;

namespace Rpms.Tests.Reviews;

/// <summary>Decisions and project creation (BR-03, BR-05, BR-08; TC-09, 10, 11) and the project queries.</summary>
public class DecisionsEndpointsTests(RpmsApiFactory factory) : IClassFixture<RpmsApiFactory>
{
    private readonly ModuleBWorld _world = new(factory);

    private sealed record Setup(
        Account Office, Account Pi, Account Committee, Account FirstReviewer, Account SecondReviewer,
        int CallId, int ProposalId, int PiFaculty);

    /// <summary>
    /// A proposal UNDER_REVIEW (18 months, 450,000,000 as in TC-11) with 2 reviews in round 1, submitted unless
    /// <paramref name="secondOpen"/> leaves the second one ASSIGNED.
    /// </summary>
    private async Task<Setup> SetupAsync(bool secondOpen = false)
    {
        var faculty = await _world.UnitAsync();
        var office = await _world.AccountAsync(Roles.ResearchOffice);
        var pi = await _world.AccountAsync(Roles.PrincipalInvestigator, faculty);
        var committee = await _world.AccountAsync(Roles.Committee, faculty);
        var first = await _world.ReviewerAsync(await _world.UnitAsync());
        var second = await _world.ReviewerAsync(await _world.UnitAsync());
        var (callId, _) = await _world.CallAsync(committee.UserId);
        var proposalId = await _world.ProposalAsync(callId, faculty, pi.ResearcherId, ProposalStatus.UnderReview);

        await _world.DbAsync(db =>
        {
            var proposal = db.Proposals.Single(p => p.ProposalId == proposalId);
            proposal.DurationMonths = 18;
            proposal.RequestedBudget = 450_000_000m;
            db.ProposalBudgetItems.AddRange(
                new ProposalBudgetItem { ProposalId = proposalId, Category = BudgetCategory.Personnel, Amount = 250_000_000m },
                new ProposalBudgetItem { ProposalId = proposalId, Category = BudgetCategory.Equipment, Amount = 150_000_000m },
                new ProposalBudgetItem { ProposalId = proposalId, Category = BudgetCategory.Publication, Amount = 50_000_000m });
            db.ProposalMilestones.AddRange(
                new ProposalMilestone { ProposalId = proposalId, Code = "M1", Title = "Data", TargetMonth = 6 },
                new ProposalMilestone { ProposalId = proposalId, Code = "M2", Title = "Report", TargetMonth = 18 });
            db.Reviews.AddRange(Review(proposalId, first.ReviewerId, 80m), Review(proposalId, second.ReviewerId, secondOpen ? null : 71m));
            return db.SaveChangesAsync();
        });

        return new Setup(office, pi, committee, first, second, callId, proposalId, faculty);
    }

    private static Review Review(int proposalId, int reviewerId, decimal? score, int round = 1) => new()
    {
        ProposalId = proposalId, ReviewerId = reviewerId, RoundNo = round, AssignedAt = DateTime.UtcNow,
        Status = score is null ? ReviewStatus.Assigned : ReviewStatus.Submitted,
        TotalScore = score, Recommendation = score is null ? null : Recommendation.Fund,
    };

    private static DecisionRequest Approve(decimal budget = 420_000_000m) =>
        new("APPROVED", "Test rationale", budget, new DateOnly(2026, 6, 1));

    private static Task<HttpResponseMessage> DecideAsync(Account account, int proposalId, DecisionRequest request) =>
        account.Client.PostAsJsonAsync($"/api/v1/proposals/{proposalId}/decisions", request);

    private static Task<HttpResponseMessage> ReadDecisionsAsync(Account account, int proposalId) =>
        account.Client.GetAsync($"/api/v1/proposals/{proposalId}/decisions");

    [Fact]
    public async Task Approval_creates_the_project_with_milestones_budget_and_history() // TC-11
    {
        var s = await SetupAsync();

        var response = await DecideAsync(s.Committee, s.ProposalId, Approve());

        var decision = await ReadAsync<DecisionResponse>(response, HttpStatusCode.Created);
        Assert.NotNull(response.Headers.Location);
        Assert.Equal(("APPROVED", 1, 420_000_000m), (decision.Outcome, decision.RoundNo, decision.ApprovedBudget));
        var projectId = Assert.IsType<int>(decision.ProjectId);
        var project = await _world.DbAsync(db => db.Projects.SingleAsync(p => p.ProjectId == projectId));
        Assert.Equal((ProjectStatus.Active, new DateOnly(2027, 11, 30)), (project.Status, project.EndDate));
        Assert.Matches("^RPMS-2026-\\d{3}$", project.ProjectCode);
        var milestones = await _world.DbAsync(db => db.Milestones.Where(m => m.ProjectId == projectId)
            .OrderBy(m => m.Code).Select(m => m.DueDate).ToListAsync());
        Assert.Equal([new DateOnly(2026, 11, 30), new DateOnly(2027, 11, 30)], milestones);
        var budget = await _world.DbAsync(db => db.Budgets.Where(b => b.ProjectId == projectId)
            .ToDictionaryAsync(b => b.Category, b => b.PlannedAmount));
        Assert.Equal(233_334_000m, budget[BudgetCategory.Personnel]);
        Assert.Equal(420_000_000m, budget.Values.Sum());
        Assert.Equal(ProposalStatus.Approved, await _world.ProposalStatusAsync(s.ProposalId));
        Assert.Equal(["APPROVED"], await _world.HistoryAsync(WorkflowEntityType.Proposal, s.ProposalId));
        Assert.Equal(["ACTIVE"], await _world.HistoryAsync(WorkflowEntityType.Project, projectId));
        await AssertProblemAsync(await DecideAsync(s.Committee, s.ProposalId, Approve()),
            HttpStatusCode.Conflict, ErrorCodes.InvalidStateTransition);
    }

    [Theory]
    [InlineData("REJECTED", ProposalStatus.Rejected)]
    [InlineData("REVISION_REQUIRED", ProposalStatus.RevisionRequired)]
    public async Task Other_outcomes_change_the_proposal_without_a_project(string outcome, ProposalStatus expected)
    {
        var s = await SetupAsync();

        var decision = await ReadAsync<DecisionResponse>(
            await DecideAsync(s.Committee, s.ProposalId, new DecisionRequest(outcome)), HttpStatusCode.Created);

        Assert.Null(decision.ProjectId);
        Assert.Equal(expected, await _world.ProposalStatusAsync(s.ProposalId));
        Assert.False(await _world.DbAsync(db => db.Projects.AnyAsync(p => p.ProposalId == s.ProposalId)));
        Assert.Equal([outcome], await _world.HistoryAsync(WorkflowEntityType.Proposal, s.ProposalId));
    }

    [Fact]
    public async Task Only_the_committee_of_the_call_who_is_not_a_member_may_decide() // TC-09, BR-05
    {
        var s = await SetupAsync();
        var outsider = await _world.AccountAsync(Roles.Committee);

        await AssertProblemAsync(await DecideAsync(outsider, s.ProposalId, Approve()),
            HttpStatusCode.Forbidden, ErrorCodes.CommitteeUnauthorized);
        Assert.Equal(HttpStatusCode.Forbidden, (await DecideAsync(s.Office, s.ProposalId, Approve())).StatusCode);
        await _world.DbAsync(db =>
        {
            db.ProposalMembers.Add(new ProposalMember { ProposalId = s.ProposalId, ResearcherId = s.Committee.ResearcherId });
            return db.SaveChangesAsync();
        });
        await AssertProblemAsync(await DecideAsync(s.Committee, s.ProposalId, Approve()),
            HttpStatusCode.Forbidden, ErrorCodes.CommitteeUnauthorized);

        Assert.Equal(ProposalStatus.UnderReview, await _world.ProposalStatusAsync(s.ProposalId));
    }

    [Fact]
    public async Task A_decision_needs_complete_reviews() // TC-10, BR-08
    {
        var open = await SetupAsync(secondOpen: true);

        await AssertProblemAsync(await DecideAsync(open.Committee, open.ProposalId, Approve()),
            HttpStatusCode.UnprocessableEntity, ErrorCodes.ReviewsIncomplete);

        // A declined review no longer blocks, but one submitted review is not enough.
        await _world.DbAsync(db => db.Reviews
            .Where(r => r.ProposalId == open.ProposalId && r.Status == ReviewStatus.Assigned)
            .ExecuteUpdateAsync(u => u.SetProperty(r => r.Status, ReviewStatus.Declined)));
        await AssertProblemAsync(await DecideAsync(open.Committee, open.ProposalId, Approve()),
            HttpStatusCode.UnprocessableEntity, ErrorCodes.ReviewsIncomplete);
        Assert.Equal(ProposalStatus.UnderReview, await _world.ProposalStatusAsync(open.ProposalId));
    }

    [Fact]
    public async Task The_request_is_validated_and_nothing_is_written_on_failure()
    {
        var s = await SetupAsync();

        await AssertProblemAsync(await DecideAsync(s.Committee, s.ProposalId, Approve(450_000_001m)),
            HttpStatusCode.UnprocessableEntity, ErrorCodes.BudgetExceeded);
        await AssertValidationAsync(
            await DecideAsync(s.Committee, s.ProposalId, new DecisionRequest("APPROVED")), "approvedBudget");
        await AssertValidationAsync(await DecideAsync(
            s.Committee, s.ProposalId, new DecisionRequest("APPROVED", null, 1_000m, new DateOnly(9999, 12, 1))), "startDate");
        await AssertValidationAsync(await DecideAsync(
            s.Committee, s.ProposalId, new DecisionRequest("REJECTED", null, 1_000m)), "approvedBudget");
        await AssertValidationAsync(
            await DecideAsync(s.Committee, s.ProposalId, new DecisionRequest("MAYBE")), "outcome");
        await AssertProblemAsync(await DecideAsync(s.Committee, int.MaxValue, Approve()),
            HttpStatusCode.NotFound, ErrorCodes.NotFound);

        Assert.False(await _world.DbAsync(db => db.Decisions.AnyAsync(d => d.ProposalId == s.ProposalId)));
    }

    [Fact]
    public async Task Scores_and_decisions_are_shown_according_to_the_role()
    {
        var s = await SetupAsync();
        var admin = new Account(await _world.SignInAsync(factory.AdminEmail, factory.AdminPassword), 0, 0, 0);

        var before = await ReadAsync<ProposalDecisionsResponse>(await ReadDecisionsAsync(s.Committee, s.ProposalId));
        var round = Assert.Single(before.Rounds);
        Assert.Equal((75.50m, 2, null), (round.AverageScore, round.Reviews.Count, round.Decision));
        Assert.All(round.Reviews, r => Assert.NotNull(r.ReviewerName));
        Assert.Empty((await ReadAsync<ProposalDecisionsResponse>(await ReadDecisionsAsync(s.Pi, s.ProposalId))).Rounds);

        await ReadAsync<DecisionResponse>(await DecideAsync(s.Committee, s.ProposalId, Approve()), HttpStatusCode.Created);

        var forPi = Assert.Single(
            (await ReadAsync<ProposalDecisionsResponse>(await ReadDecisionsAsync(s.Pi, s.ProposalId))).Rounds);
        Assert.Equal("APPROVED", forPi.Decision!.Outcome);
        Assert.All(forPi.Reviews, r => Assert.True(r.ReviewerId is null && r.ReviewerName is null));
        var forAdmin = Assert.Single(
            (await ReadAsync<ProposalDecisionsResponse>(await ReadDecisionsAsync(admin, s.ProposalId))).Rounds);
        Assert.Equal((75.50m, 0), (forAdmin.AverageScore, forAdmin.Reviews.Count));
        await AssertProblemAsync(await ReadDecisionsAsync(s.FirstReviewer, s.ProposalId),
            HttpStatusCode.Forbidden, ErrorCodes.ForbiddenResource);
        var otherCommittee = await _world.AccountAsync(Roles.Committee);
        await AssertProblemAsync(await ReadDecisionsAsync(otherCommittee, s.ProposalId),
            HttpStatusCode.Forbidden, ErrorCodes.ForbiddenResource);
    }

    [Fact]
    public async Task Projects_are_listed_and_opened_within_the_callers_scope()
    {
        var s = await SetupAsync();
        var decision = await ReadAsync<DecisionResponse>(
            await DecideAsync(s.Committee, s.ProposalId, Approve()), HttpStatusCode.Created);
        var id = decision.ProjectId!.Value;
        var outsider = await _world.AccountAsync(Roles.Researcher, await _world.UnitAsync());

        foreach (var account in new[] { s.Pi, s.Office, s.Committee })
        {
            var page = await ReadAsync<PagedResult<ProjectSummaryResponse>>(
                await account.Client.GetAsync($"/api/v1/projects?callId={s.CallId}&status=ACTIVE&sortBy=startDate"));
            Assert.Equal(id, Assert.Single(page.Items).ProjectId);
        }

        var detail = await ReadAsync<ProjectDetailResponse>(await s.Pi.Client.GetAsync($"/api/v1/projects/{id}"));
        Assert.Equal((420_000_000m, 450_000_000m, 18), (detail.Project.ApprovedBudget, detail.RequestedBudget, detail.DurationMonths));
        Assert.True(Assert.Single(detail.Members).IsPi);

        var empty = await ReadAsync<PagedResult<ProjectSummaryResponse>>(await outsider.Client.GetAsync("/api/v1/projects"));
        Assert.Empty(empty.Items);
        await AssertProblemAsync(await outsider.Client.GetAsync($"/api/v1/projects/{id}"),
            HttpStatusCode.Forbidden, ErrorCodes.ForbiddenResource);
        await AssertProblemAsync(await s.Pi.Client.GetAsync($"/api/v1/projects/{int.MaxValue}"),
            HttpStatusCode.NotFound, ErrorCodes.NotFound);
        Assert.Equal(HttpStatusCode.Forbidden, (await s.FirstReviewer.Client.GetAsync("/api/v1/projects")).StatusCode);
    }

    [Fact]
    public async Task Approvals_at_the_same_moment_never_fail_with_500_or_share_a_code()
    {
        var setups = new[] { await SetupAsync(), await SetupAsync(), await SetupAsync() };

        var responses = await Task.WhenAll(setups.Select(s => DecideAsync(s.Committee, s.ProposalId, Approve())));
        // The same proposal decided twice at once: only one decision may exist.
        var same = await SetupAsync();
        var twice = await Task.WhenAll(
            DecideAsync(same.Committee, same.ProposalId, Approve()),
            DecideAsync(same.Committee, same.ProposalId, new DecisionRequest("REJECTED")));

        Assert.All(responses.Concat(twice), r => Assert.Contains(r.StatusCode, new[] { HttpStatusCode.Created, HttpStatusCode.Conflict }));
        Assert.Single(twice, r => r.StatusCode == HttpStatusCode.Created);
        var codes = await _world.DbAsync(db => db.Projects.Select(p => p.ProjectCode).ToListAsync());
        Assert.Equal(codes.Count, codes.Distinct().Count());
    }
}
