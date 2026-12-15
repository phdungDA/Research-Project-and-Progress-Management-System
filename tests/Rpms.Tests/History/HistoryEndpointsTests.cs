using System.Net;
using System.Net.Http.Json;
using Rpms.Contracts.Common;
using Rpms.Contracts.Decisions;
using Rpms.Contracts.History;
using Rpms.Contracts.Reviews;
using Rpms.Domain;
using Rpms.Domain.Deliverables;
using Rpms.Domain.Enums;
using Rpms.Domain.Expenses;
using Rpms.Domain.History;
using Rpms.Domain.Proposals;
using Rpms.Tests.Infrastructure;
using Rpms.Tests.Reviews;
using static Rpms.Tests.Reviews.ModuleBWorld;

namespace Rpms.Tests.History;

/// <summary>GET /history (SRS 7.2): the access of the source record (SRS 4.4) and blind review.</summary>
public class HistoryEndpointsTests(RpmsApiFactory factory) : IClassFixture<RpmsApiFactory>
{
    private readonly ModuleBWorld _world = new(factory);

    private sealed record Setup(
        Account Office, Account Pi, Account Reviewer, Account Second, Account Committee, Account Stranger,
        int CallId, int[] Criteria, int ProposalId, int ReviewId, int SecondReviewId);

    /// <summary>A submitted proposal that the office has assigned to two reviewers.</summary>
    private async Task<Setup> SetupAsync()
    {
        var faculty = await _world.UnitAsync();
        var office = await _world.AccountAsync(Roles.ResearchOffice);
        var pi = await _world.AccountAsync(Roles.PrincipalInvestigator, faculty);
        var first = await _world.ReviewerAsync(await _world.UnitAsync());
        var second = await _world.ReviewerAsync(await _world.UnitAsync());
        var committee = await _world.AccountAsync(Roles.Committee);
        var stranger = await _world.AccountAsync(Roles.PrincipalInvestigator, faculty);
        var (callId, criteria) = await _world.CallAsync(committee.UserId);
        var proposalId = await _world.ProposalAsync(callId, faculty, pi.ResearcherId);

        var reviews = await ReadAsync<List<ReviewSummaryResponse>>(
            await office.Client.PostAsJsonAsync(
                $"/api/v1/proposals/{proposalId}/reviewers",
                new AssignReviewersRequest([first.ReviewerId, second.ReviewerId])),
            HttpStatusCode.Created);
        var reviewId = reviews.Single(r => r.ReviewerId == first.ReviewerId).ReviewId;
        var secondReviewId = reviews.Single(r => r.ReviewerId == second.ReviewerId).ReviewId;
        return new Setup(
            office, pi, first, second, committee, stranger, callId, criteria, proposalId, reviewId, secondReviewId);
    }

    private static Task<HttpResponseMessage> GetAsync(Account account, string type, int id, string more = "") =>
        account.Client.GetAsync($"/api/v1/history?entityType={type}&entityId={id}{more}");

    private static async Task<IReadOnlyList<HistoryEntryResponse>> ReadHistoryAsync(Account account, string type, int id) =>
        (await ReadAsync<PagedResult<HistoryEntryResponse>>(await GetAsync(account, type, id))).Items;

    /// <summary>A decision needs every assigned review submitted (BR-08).</summary>
    private static async Task SubmitBothAsync(Setup s)
    {
        await SubmitAsync(s, s.Reviewer, s.ReviewId);
        await SubmitAsync(s, s.Second, s.SecondReviewId);
    }

    private static async Task SubmitAsync(Setup s, Account reviewer, int reviewId)
    {
        var url = $"/api/v1/reviews/{reviewId}";
        (await reviewer.Client.PostAsync($"{url}/accept", null)).EnsureSuccessStatusCode();
        var scores = new decimal[] { 8, 7, 4 }.Select((score, i) => new CriterionScoreRequest(s.Criteria[i], score));
        (await reviewer.Client.PutAsJsonAsync($"{url}/scores", new SaveScoresRequest(scores.ToList(), "Comment", "FUND")))
            .EnsureSuccessStatusCode();
        (await reviewer.Client.PostAsync($"{url}/submit", null)).EnsureSuccessStatusCode();
    }

    [Fact]
    public async Task Rows_come_oldest_first_with_who_and_when_and_can_be_reversed()
    {
        var s = await SetupAsync();
        await SubmitBothAsync(s);

        var page = await ReadAsync<PagedResult<HistoryEntryResponse>>(
            await GetAsync(s.Office, "REVIEW", s.ReviewId));

        Assert.Equal(["ASSIGNED", "SUBMITTED"], page.Items.Select(x => x.ToStatus));
        Assert.Equal([null, "ASSIGNED"], page.Items.Select(x => x.FromStatus));
        Assert.Equal([s.Office.UserId, s.Reviewer.UserId], page.Items.Select(x => x.ChangedBy!.Value));
        Assert.EndsWith("@rpms.test", page.Items[0].ChangedByName); // no researcher profile: sign-in email
        Assert.StartsWith("Dr ", page.Items[1].ChangedByName);
        Assert.All(page.Items, x => Assert.Equal(DateTimeKind.Utc, x.ChangedAt.Kind));
        Assert.Equal(2, page.TotalCount);

        var newest = await ReadAsync<PagedResult<HistoryEntryResponse>>(
            await GetAsync(s.Office, "review", s.ReviewId, "&sortDir=desc&pageSize=1"));
        Assert.Equal("SUBMITTED", Assert.Single(newest.Items).ToStatus);
        Assert.Equal(2, newest.TotalPages);
    }

    [Fact]
    public async Task Proposal_history_follows_who_can_read_the_proposal()
    {
        var s = await SetupAsync();

        foreach (var account in new[] { s.Office, s.Pi, s.Committee })
        {
            Assert.Equal("UNDER_REVIEW", Assert.Single(await ReadHistoryAsync(account, "PROPOSAL", s.ProposalId)).ToStatus);
        }

        await AssertProblemAsync(await GetAsync(s.Stranger, "PROPOSAL", s.ProposalId),
            HttpStatusCode.Forbidden, ErrorCodes.ForbiddenResource);
        // A reviewer sees the proposal only after confirming no conflict of interest.
        Assert.Equal(HttpStatusCode.Forbidden, (await GetAsync(s.Reviewer, "PROPOSAL", s.ProposalId)).StatusCode);
    }

    [Fact]
    public async Task The_pi_sees_review_history_after_the_decision_and_never_who_reviewed()
    {
        var s = await SetupAsync();
        await SubmitBothAsync(s);
        Assert.Equal(HttpStatusCode.Forbidden, (await GetAsync(s.Pi, "REVIEW", s.ReviewId)).StatusCode);

        (await s.Committee.Client.PostAsJsonAsync(
            $"/api/v1/proposals/{s.ProposalId}/decisions", new DecisionRequest("REJECTED"))).EnsureSuccessStatusCode();

        var rows = await ReadHistoryAsync(s.Pi, "REVIEW", s.ReviewId);
        Assert.Equal(["ASSIGNED", "SUBMITTED"], rows.Select(x => x.ToStatus));
        Assert.All(rows, x => Assert.Equal((null, null), (x.ChangedBy, x.ChangedByName)));
        Assert.All(await ReadHistoryAsync(s.Committee, "REVIEW", s.ReviewId), x => Assert.NotNull(x.ChangedBy));
    }

    [Fact]
    public async Task Call_history_is_hidden_from_a_role_that_cannot_read_the_call()
    {
        var s = await SetupAsync();

        Assert.Empty(await ReadHistoryAsync(s.Pi, "CALL", s.CallId)); // inserted directly, so nothing was recorded
        Assert.Equal(HttpStatusCode.Forbidden, (await GetAsync(s.Reviewer, "CALL", s.CallId)).StatusCode);
    }

    [Fact]
    public async Task Project_deliverable_and_expense_history_follow_the_project()
    {
        var s = await SetupAsync();
        await SubmitBothAsync(s);
        // A submitted proposal always has a budget plan; the one inserted by the helper has none.
        await _world.DbAsync(db =>
        {
            db.ProposalBudgetItems.Add(new ProposalBudgetItem
            {
                ProposalId = s.ProposalId, Category = BudgetCategory.Equipment, Amount = 100_000_000m,
            });
            return db.SaveChangesAsync();
        });
        (await s.Committee.Client.PostAsJsonAsync(
            $"/api/v1/proposals/{s.ProposalId}/decisions",
            new DecisionRequest("APPROVED", null, 100_000_000m, new DateOnly(2026, 1, 1)))).EnsureSuccessStatusCode();

        // Modules C has no endpoints yet: insert the records and one history row of each directly.
        var (projectId, deliverableId, expenseId) = await _world.DbAsync(async db =>
        {
            var project = db.Projects.Single(p => p.ProposalId == s.ProposalId);
            var deliverable = new Deliverable
            {
                ProjectId = project.ProjectId, Title = "Report", Type = DeliverableType.Report, BlobName = "b",
                OriginalFileName = "r.pdf", SubmittedBy = s.Pi.UserId, SubmittedAt = DateTime.UtcNow,
            };
            var budget = db.Budgets.Single(b => b.ProjectId == project.ProjectId);
            db.Deliverables.Add(deliverable);
            await db.SaveChangesAsync();
            var expense = new Expense
            {
                BudgetId = budget.BudgetId, Description = "Sensor", Amount = 100m,
                ExpenseDate = new DateOnly(2026, 2, 1), CreatedBy = s.Pi.UserId,
            };
            db.Expenses.Add(expense);
            await db.SaveChangesAsync();
            db.WorkflowStatusHistory.AddRange(
                Row(WorkflowEntityType.Deliverable, deliverable.DeliverableId),
                Row(WorkflowEntityType.Expense, expense.ExpenseId));
            await db.SaveChangesAsync();
            return (project.ProjectId, deliverable.DeliverableId, expense.ExpenseId);

            WorkflowStatusHistory Row(WorkflowEntityType type, int id) => new()
            {
                EntityType = type, EntityId = id, ToStatus = "NEW", ChangedBy = s.Pi.UserId, ChangedAt = DateTime.UtcNow,
            };
        });

        foreach (var (type, id) in new[] { ("PROJECT", projectId), ("DELIVERABLE", deliverableId), ("EXPENSE", expenseId) })
        {
            Assert.Single(await ReadHistoryAsync(s.Pi, type, id));
            Assert.Single(await ReadHistoryAsync(s.Office, type, id));
            Assert.Equal(HttpStatusCode.Forbidden, (await GetAsync(s.Stranger, type, id)).StatusCode);
        }
    }

    [Theory]
    [InlineData("CALL")]
    [InlineData("PROPOSAL")]
    [InlineData("REVIEW")]
    [InlineData("PROJECT")]
    [InlineData("DELIVERABLE")]
    [InlineData("EXPENSE")]
    public async Task An_unknown_record_is_not_found(string type)
    {
        var office = await _world.AccountAsync(Roles.ResearchOffice);

        await AssertProblemAsync(await GetAsync(office, type, 999_999), HttpStatusCode.NotFound, ErrorCodes.NotFound);
    }

    [Fact]
    public async Task Bad_queries_are_rejected_and_sign_in_is_required()
    {
        var office = await _world.AccountAsync(Roles.ResearchOffice);

        await AssertValidationAsync(await GetAsync(office, "BUDGET", 1), "entityType");
        await AssertValidationAsync(await office.Client.GetAsync("/api/v1/history?entityType=CALL"), "entityId");
        await AssertValidationAsync(await GetAsync(office, "CALL", 0), "entityId");
        await AssertValidationAsync(await GetAsync(office, "CALL", 1, "&sortBy=note"), "sortBy");
        await AssertValidationAsync(await GetAsync(office, "CALL", 1, "&search=x"), "search");
        Assert.Equal(HttpStatusCode.Unauthorized,
            (await factory.CreateClient().GetAsync("/api/v1/history?entityType=CALL&entityId=1")).StatusCode);
    }
}
