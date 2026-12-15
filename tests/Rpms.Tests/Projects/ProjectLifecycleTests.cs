using System.Net;
using System.Net.Http.Json;
using Microsoft.EntityFrameworkCore;
using Rpms.Contracts.Projects;
using Rpms.Domain;
using Rpms.Domain.Budgets;
using Rpms.Domain.Deliverables;
using Rpms.Domain.Enums;
using Rpms.Domain.Expenses;
using Rpms.Domain.Milestones;
using Rpms.Domain.Projects;
using Rpms.Domain.Proposals;
using Rpms.Tests.Infrastructure;
using Rpms.Tests.Reviews;
using static Rpms.Tests.Reviews.ModuleBWorld;

namespace Rpms.Tests.Projects;

/// <summary>Final evaluation, close and cancel (SRS 2.2, 7.2; BR-05, BR-09; TC-14, TC-30).</summary>
public class ProjectLifecycleTests(RpmsApiFactory factory) : IClassFixture<RpmsApiFactory>
{
    private readonly ModuleBWorld _world = new(factory);

    private sealed record Setup(
        Account Office, Account Pi, Account Committee, int CallId, int ProjectId, int MilestoneId, int BudgetId);

    /// <summary>An ACTIVE project with one milestone and one budget line.</summary>
    private async Task<Setup> SetupAsync(bool completed = true)
    {
        var faculty = await _world.UnitAsync();
        var office = await _world.AccountAsync(Roles.ResearchOffice);
        var pi = await _world.AccountAsync(Roles.PrincipalInvestigator, faculty);
        var committee = await _world.AccountAsync(Roles.Committee, faculty);
        var (callId, _) = await _world.CallAsync(committee.UserId);
        var proposalId = await _world.ProposalAsync(callId, faculty, pi.ResearcherId, ProposalStatus.Approved);
        var (projectId, milestoneId, budgetId) = await _world.DbAsync(async db =>
        {
            var project = new Project
            {
                ProposalId = proposalId, OrgId = faculty, ProjectCode = $"T-{proposalId}",
                StartDate = new DateOnly(2026, 1, 1), EndDate = new DateOnly(2027, 12, 31),
            };
            db.Projects.Add(project);
            await db.SaveChangesAsync();
            var milestone = new Milestone
            {
                ProjectId = project.ProjectId, Code = "M1", Title = "Report", DueDate = new DateOnly(2026, 6, 30),
                CompletionPct = completed ? 100 : 50,
                Status = completed ? MilestoneStatus.Completed : MilestoneStatus.InProgress,
            };
            var budget = new Budget
            {
                ProjectId = project.ProjectId, Category = BudgetCategory.Personnel, PlannedAmount = 100_000_000m,
            };
            db.AddRange(milestone, budget);
            await db.SaveChangesAsync();
            return (project.ProjectId, milestone.MilestoneId, budget.BudgetId);
        });

        return new Setup(office, pi, committee, callId, projectId, milestoneId, budgetId);
    }

    private static Task<HttpResponseMessage> EvaluateAsync(Account account, int projectId, decimal? score = 82.5m) =>
        account.Client.PostAsJsonAsync(
            $"/api/v1/projects/{projectId}/evaluation", new FinalEvaluationRequest(score, "Test conclusion"));

    private static Task<HttpResponseMessage> CloseAsync(Account account, int projectId) =>
        account.Client.PatchAsync($"/api/v1/projects/{projectId}/close", null);

    private static Task<HttpResponseMessage> CancelAsync(Account account, int projectId, string reason = "Test reason") =>
        account.Client.PatchAsJsonAsync($"/api/v1/projects/{projectId}/cancel", new CancelProjectRequest(reason));

    private Task<ProjectStatus> StatusAsync(int projectId) =>
        _world.DbAsync(db => db.Projects.Where(p => p.ProjectId == projectId).Select(p => p.Status).SingleAsync());

    private Task<int> DeliverableAsync(Setup s, bool required, DeliverableStatus status) => _world.DbAsync(async db =>
    {
        var deliverable = new Deliverable
        {
            ProjectId = s.ProjectId, Title = "Report", Type = DeliverableType.Report, IsRequired = required,
            BlobName = "test", OriginalFileName = "test.pdf", Status = status,
            SubmittedBy = s.Pi.UserId, SubmittedAt = DateTime.UtcNow,
        };
        db.Deliverables.Add(deliverable);
        await db.SaveChangesAsync();
        return deliverable.DeliverableId;
    });

    [Fact]
    public async Task Evaluation_then_closure_moves_the_project_and_writes_history()
    {
        var s = await SetupAsync();
        await DeliverableAsync(s, required: true, DeliverableStatus.Verified);
        await DeliverableAsync(s, required: false, DeliverableStatus.Rejected); // optional: does not block (BR-09)

        var response = await EvaluateAsync(s.Committee, s.ProjectId);

        var evaluation = await ReadAsync<FinalEvaluationResponse>(response, HttpStatusCode.Created);
        Assert.NotNull(response.Headers.Location);
        Assert.Equal((82.5m, "GOOD"), (evaluation.Score, evaluation.Grade));
        Assert.Equal(s.Committee.UserId, evaluation.CommitteeUserId);
        Assert.Equal(ProjectStatus.Evaluated, await StatusAsync(s.ProjectId));
        await AssertProblemAsync(await EvaluateAsync(s.Committee, s.ProjectId),
            HttpStatusCode.Conflict, ErrorCodes.InvalidStateTransition);
        await AssertProblemAsync(await CancelAsync(s.Office, s.ProjectId),
            HttpStatusCode.Conflict, ErrorCodes.InvalidStateTransition);

        var closed = await ReadAsync<ProjectDetailResponse>(await CloseAsync(s.Office, s.ProjectId));

        Assert.Equal("CLOSED", closed.Project.Status);
        Assert.Equal("GOOD", closed.Evaluation!.Grade);
        Assert.Equal(["EVALUATED", "CLOSED"], await _world.HistoryAsync(WorkflowEntityType.Project, s.ProjectId));
        await AssertProblemAsync(await CloseAsync(s.Office, s.ProjectId),
            HttpStatusCode.Conflict, ErrorCodes.InvalidStateTransition);
    }

    [Fact]
    public async Task An_unfinished_milestone_blocks_the_evaluation() // TC-14
    {
        var s = await SetupAsync(completed: false);

        await AssertProblemAsync(await EvaluateAsync(s.Committee, s.ProjectId),
            HttpStatusCode.UnprocessableEntity, ErrorCodes.ProjectNotReady);

        Assert.Equal(ProjectStatus.Active, await StatusAsync(s.ProjectId));
        Assert.False(await _world.DbAsync(db => db.FinalEvaluations.AnyAsync(e => e.ProjectId == s.ProjectId)));
        Assert.Empty(await _world.HistoryAsync(WorkflowEntityType.Project, s.ProjectId));
    }

    [Theory]
    [InlineData(DeliverableStatus.Submitted)]
    [InlineData(DeliverableStatus.Rejected)]
    public async Task A_required_deliverable_that_is_not_verified_blocks_the_evaluation(DeliverableStatus status) // BR-09
    {
        var s = await SetupAsync();
        await DeliverableAsync(s, required: true, status);

        await AssertProblemAsync(await EvaluateAsync(s.Committee, s.ProjectId),
            HttpStatusCode.UnprocessableEntity, ErrorCodes.ProjectNotReady);
    }

    [Theory]
    [InlineData(ExpenseStatus.PendingPi)]
    [InlineData(ExpenseStatus.PendingRo)]
    public async Task A_pending_expense_blocks_the_evaluation_until_it_is_settled(ExpenseStatus status) // BR-09
    {
        var s = await SetupAsync();
        var expenseId = await _world.DbAsync(async db =>
        {
            var expense = new Expense
            {
                BudgetId = s.BudgetId, Description = "Test", Amount = 1_000_000m,
                ExpenseDate = new DateOnly(2026, 2, 1), Status = status, CreatedBy = s.Pi.UserId,
            };
            db.Expenses.Add(expense);
            await db.SaveChangesAsync();
            return expense.ExpenseId;
        });

        var blocked = await EvaluateAsync(s.Committee, s.ProjectId);
        var body = await blocked.Content.ReadAsStringAsync();
        Assert.Equal(HttpStatusCode.UnprocessableEntity, blocked.StatusCode);
        Assert.Contains(ErrorCodes.ProjectNotReady, body);
        Assert.Contains("1 expenses pending approval", body);
        Assert.Equal(ProjectStatus.Active, await StatusAsync(s.ProjectId));

        await _world.DbAsync(db => db.Expenses.Where(e => e.ExpenseId == expenseId)
            .ExecuteUpdateAsync(u => u.SetProperty(e => e.Status, ExpenseStatus.Approved)));

        Assert.Equal(HttpStatusCode.Created, (await EvaluateAsync(s.Committee, s.ProjectId)).StatusCode);
    }

    [Fact]
    public async Task Only_a_committee_member_of_the_call_outside_the_project_evaluates() // BR-05
    {
        var s = await SetupAsync();
        var outsider = await _world.AccountAsync(Roles.Committee);

        await AssertProblemAsync(await EvaluateAsync(outsider, s.ProjectId),
            HttpStatusCode.Forbidden, ErrorCodes.CommitteeUnauthorized);
        Assert.Equal(HttpStatusCode.Forbidden, (await EvaluateAsync(s.Office, s.ProjectId)).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await EvaluateAsync(s.Pi, s.ProjectId)).StatusCode);
        await _world.DbAsync(async db =>
        {
            var proposalId = await db.Projects.Where(p => p.ProjectId == s.ProjectId).Select(p => p.ProposalId).SingleAsync();
            db.ProposalMembers.Add(new ProposalMember { ProposalId = proposalId, ResearcherId = s.Committee.ResearcherId });
            return await db.SaveChangesAsync();
        });
        await AssertProblemAsync(await EvaluateAsync(s.Committee, s.ProjectId),
            HttpStatusCode.Forbidden, ErrorCodes.CommitteeUnauthorized);

        Assert.Equal(ProjectStatus.Active, await StatusAsync(s.ProjectId));
    }

    [Fact]
    public async Task Requests_are_validated_and_only_the_office_closes_or_cancels()
    {
        var s = await SetupAsync();

        await AssertValidationAsync(await EvaluateAsync(s.Committee, s.ProjectId, null), "score");
        await AssertValidationAsync(await EvaluateAsync(s.Committee, s.ProjectId, 100.5m), "score");
        await AssertValidationAsync(await EvaluateAsync(s.Committee, s.ProjectId, 80.555m), "score");
        await AssertValidationAsync(await CancelAsync(s.Office, s.ProjectId, "  "), "reason");
        await AssertProblemAsync(await EvaluateAsync(s.Committee, int.MaxValue),
            HttpStatusCode.NotFound, ErrorCodes.NotFound);
        await AssertProblemAsync(await CloseAsync(s.Office, int.MaxValue), HttpStatusCode.NotFound, ErrorCodes.NotFound);
        await AssertProblemAsync(await CancelAsync(s.Office, int.MaxValue), HttpStatusCode.NotFound, ErrorCodes.NotFound);
        foreach (var account in new[] { s.Pi, s.Committee })
        {
            Assert.Equal(HttpStatusCode.Forbidden, (await CloseAsync(account, s.ProjectId)).StatusCode);
            Assert.Equal(HttpStatusCode.Forbidden, (await CancelAsync(account, s.ProjectId)).StatusCode);
        }

        await AssertProblemAsync(await CloseAsync(s.Office, s.ProjectId),
            HttpStatusCode.Conflict, ErrorCodes.InvalidStateTransition);
    }

    [Fact]
    public async Task Cancelling_rejects_the_pending_expenses_with_history() // TC-30
    {
        var s = await SetupAsync(completed: false);
        var ids = await _world.DbAsync(async db =>
        {
            var expenses = new[]
                {
                    ExpenseStatus.PendingPi, ExpenseStatus.PendingRo, ExpenseStatus.Approved, ExpenseStatus.Rejected,
                }
                .Select(status => new Expense
                {
                    BudgetId = s.BudgetId, Description = "Test", Amount = 1_000_000m,
                    ExpenseDate = new DateOnly(2026, 2, 1), Status = status, CreatedBy = s.Pi.UserId,
                }).ToList();
            db.Expenses.AddRange(expenses);
            await db.SaveChangesAsync();
            return expenses.Select(e => e.ExpenseId).ToArray();
        });

        var cancelled = await ReadAsync<ProjectDetailResponse>(await CancelAsync(s.Office, s.ProjectId, " No funding "));

        Assert.Equal(("CANCELLED", "No funding"), (cancelled.Project.Status, cancelled.CancelReason));
        var statuses = await _world.DbAsync(db => db.Expenses.Where(e => e.BudgetId == s.BudgetId)
            .OrderBy(e => e.ExpenseId).Select(e => e.Status).ToListAsync());
        Assert.Equal(
            [ExpenseStatus.Rejected, ExpenseStatus.Rejected, ExpenseStatus.Approved, ExpenseStatus.Rejected], statuses);
        Assert.Equal(["REJECTED"], await _world.HistoryAsync(WorkflowEntityType.Expense, ids[0]));
        Assert.Equal(["REJECTED"], await _world.HistoryAsync(WorkflowEntityType.Expense, ids[1]));
        Assert.Empty(await _world.HistoryAsync(WorkflowEntityType.Expense, ids[3]));
        Assert.Equal(["CANCELLED"], await _world.HistoryAsync(WorkflowEntityType.Project, s.ProjectId));
        await AssertProblemAsync(await CancelAsync(s.Office, s.ProjectId),
            HttpStatusCode.Conflict, ErrorCodes.InvalidStateTransition);
        await AssertProblemAsync(await EvaluateAsync(s.Committee, s.ProjectId),
            HttpStatusCode.Conflict, ErrorCodes.InvalidStateTransition);
    }

    [Theory]
    [InlineData(100, EvaluationGrade.Excellent)]
    [InlineData(90, EvaluationGrade.Excellent)]
    [InlineData(89.99, EvaluationGrade.Good)]
    [InlineData(75, EvaluationGrade.Good)]
    [InlineData(74.99, EvaluationGrade.Pass)]
    [InlineData(50, EvaluationGrade.Pass)]
    [InlineData(49.99, EvaluationGrade.Fail)]
    [InlineData(0, EvaluationGrade.Fail)]
    public void The_grade_follows_the_score(double score, EvaluationGrade expected) =>
        Assert.Equal(expected, FinalGrading.Of((decimal)score));
}
