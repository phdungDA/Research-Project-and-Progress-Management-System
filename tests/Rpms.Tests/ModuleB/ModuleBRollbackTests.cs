using System.Net;
using System.Net.Http.Json;
using Microsoft.EntityFrameworkCore;
using Rpms.Contracts.Decisions;
using Rpms.Contracts.Projects;
using Rpms.Contracts.Reviews;
using Rpms.Domain;
using Rpms.Domain.Budgets;
using Rpms.Domain.Enums;
using Rpms.Domain.Expenses;
using Rpms.Domain.Projects;
using Rpms.Domain.Proposals;
using Rpms.Domain.Reviews;
using Rpms.Tests.Infrastructure;
using Rpms.Tests.Reviews;
using static Rpms.Tests.Reviews.ModuleBWorld;

namespace Rpms.Tests.ModuleB;

/// <summary>
/// The operations that write several tables keep all of it or nothing (AGENTS.md section 9). A temporary CHECK
/// constraint makes one of the later writes fail inside the database.
/// </summary>
public class ModuleBRollbackTests(RpmsApiFactory factory) : IClassFixture<RpmsApiFactory>
{
    private readonly ModuleBWorld _world = new(factory);

    private async Task<HttpResponseMessage> WhileFailingAsync(
        string table, string condition, Func<Task<HttpResponseMessage>> act)
    {
        // Both values are constants of this class, never input.
        var add = $"ALTER TABLE [{table}] WITH NOCHECK ADD CONSTRAINT CK_Test_Fail CHECK ({condition})";
        var drop = $"ALTER TABLE [{table}] DROP CONSTRAINT CK_Test_Fail";
        await _world.DbAsync(db => db.Database.ExecuteSqlRawAsync(add));
        try
        {
            return await act();
        }
        finally
        {
            await _world.DbAsync(db => db.Database.ExecuteSqlRawAsync(drop));
        }
    }

    private Task<int> HistoryCountAsync() => _world.DbAsync(db => db.WorkflowStatusHistory.CountAsync());

    [Fact]
    public async Task A_failed_assignment_creates_no_review_and_leaves_the_proposal_submitted()
    {
        var unit = await _world.UnitAsync();
        var office = await _world.AccountAsync(Roles.ResearchOffice);
        var pi = await _world.AccountAsync(Roles.PrincipalInvestigator, unit);
        var first = await _world.ReviewerAsync(await _world.UnitAsync());
        var second = await _world.ReviewerAsync(await _world.UnitAsync());
        var (callId, _) = await _world.CallAsync();
        var proposalId = await _world.ProposalAsync(callId, unit, pi.ResearcherId);
        var history = await HistoryCountAsync();

        // Fails on the review history, which is written after the reviews and the proposal.
        var response = await WhileFailingAsync("Workflow_Status_History", "entity_type <> 'REVIEW'",
            () => office.Client.PostAsJsonAsync($"/api/v1/proposals/{proposalId}/reviewers",
                new AssignReviewersRequest([first.ReviewerId, second.ReviewerId])));

        Assert.Equal(HttpStatusCode.InternalServerError, response.StatusCode);
        Assert.Equal(0, await _world.ReviewCountAsync(proposalId));
        Assert.Equal(ProposalStatus.Submitted, await _world.ProposalStatusAsync(proposalId));
        Assert.Equal(history, await HistoryCountAsync());
    }

    [Fact]
    public async Task A_failed_approval_keeps_no_decision_and_no_project()
    {
        var unit = await _world.UnitAsync();
        var pi = await _world.AccountAsync(Roles.PrincipalInvestigator, unit);
        var committee = await _world.AccountAsync(Roles.Committee);
        var first = await _world.ReviewerAsync(await _world.UnitAsync());
        var second = await _world.ReviewerAsync(await _world.UnitAsync());
        var (callId, _) = await _world.CallAsync(committee.UserId);
        var proposalId = await _world.ProposalAsync(callId, unit, pi.ResearcherId, ProposalStatus.UnderReview);
        await _world.DbAsync(db =>
        {
            db.ProposalBudgetItems.Add(new ProposalBudgetItem
            {
                ProposalId = proposalId, Category = BudgetCategory.Personnel, Amount = 100_000_000m,
            });
            db.Reviews.AddRange(new[] { first, second }.Select(r => new Review
            {
                ProposalId = proposalId, ReviewerId = r.ReviewerId, RoundNo = 1, Status = ReviewStatus.Submitted,
                AssignedAt = DateTime.UtcNow, TotalScore = 80m,
            }));
            return db.SaveChangesAsync();
        });
        var history = await HistoryCountAsync();
        var url = $"/api/v1/proposals/{proposalId}/decisions";
        var approve = new DecisionRequest("APPROVED", "Test", 90_000_000m, new DateOnly(2026, 6, 1));

        // The budget lines are the last thing written.
        var response = await WhileFailingAsync("Budget", "planned_amount < 0",
            () => committee.Client.PostAsJsonAsync(url, approve));

        Assert.Equal(HttpStatusCode.InternalServerError, response.StatusCode);
        Assert.Equal(ProposalStatus.UnderReview, await _world.ProposalStatusAsync(proposalId));
        Assert.False(await _world.DbAsync(db => db.Decisions.AnyAsync(d => d.ProposalId == proposalId)));
        Assert.False(await _world.DbAsync(db => db.Projects.AnyAsync(p => p.ProposalId == proposalId)));
        Assert.Equal(history, await HistoryCountAsync());
        await ReadAsync<DecisionResponse>(await committee.Client.PostAsJsonAsync(url, approve), HttpStatusCode.Created);
    }

    private async Task<(Account Office, Account Committee, int ProjectId, int ExpenseId)> ProjectAsync(
        ExpenseStatus expenseStatus = ExpenseStatus.PendingRo)
    {
        var unit = await _world.UnitAsync();
        var office = await _world.AccountAsync(Roles.ResearchOffice);
        var pi = await _world.AccountAsync(Roles.PrincipalInvestigator, unit);
        var committee = await _world.AccountAsync(Roles.Committee);
        var (callId, _) = await _world.CallAsync(committee.UserId);
        var proposalId = await _world.ProposalAsync(callId, unit, pi.ResearcherId, ProposalStatus.Approved);
        var ids = await _world.DbAsync(async db =>
        {
            var project = new Project
            {
                ProposalId = proposalId, OrgId = unit, ProjectCode = $"T-{proposalId}",
                StartDate = new DateOnly(2026, 1, 1), EndDate = new DateOnly(2027, 12, 31),
            };
            db.Projects.Add(project);
            await db.SaveChangesAsync();
            var budget = new Budget
            {
                ProjectId = project.ProjectId, Category = BudgetCategory.Personnel, PlannedAmount = 10_000_000m,
            };
            db.Budgets.Add(budget);
            await db.SaveChangesAsync();
            var expense = new Expense
            {
                BudgetId = budget.BudgetId, Description = "Test", Amount = 1_000_000m,
                ExpenseDate = new DateOnly(2026, 2, 1), Status = expenseStatus, CreatedBy = pi.UserId,
            };
            db.Expenses.Add(expense);
            await db.SaveChangesAsync();
            return (project.ProjectId, expense.ExpenseId);
        });

        return (office, committee, ids.ProjectId, ids.ExpenseId);
    }

    [Fact]
    public async Task A_failed_cancellation_leaves_the_project_active_and_the_expense_pending()
    {
        var (office, _, projectId, expenseId) = await ProjectAsync();
        var history = await HistoryCountAsync();

        var response = await WhileFailingAsync("Expense", "status <> 'REJECTED'",
            () => office.Client.PatchAsJsonAsync(
                $"/api/v1/projects/{projectId}/cancel", new CancelProjectRequest("Test")));

        Assert.Equal(HttpStatusCode.InternalServerError, response.StatusCode);
        var state = await _world.DbAsync(async db => (
            (await db.Projects.SingleAsync(p => p.ProjectId == projectId)).Status,
            (await db.Expenses.SingleAsync(e => e.ExpenseId == expenseId)).Status));
        Assert.Equal((ProjectStatus.Active, ExpenseStatus.PendingRo), state);
        Assert.Equal(history, await HistoryCountAsync());
    }

    [Fact]
    public async Task A_failed_evaluation_keeps_no_result()
    {
        // BR-09: a PENDING_* expense would stop the evaluation with 422 before the write that this test makes fail.
        var (_, committee, projectId, _) = await ProjectAsync(ExpenseStatus.Approved);

        var response = await WhileFailingAsync("Workflow_Status_History", "entity_type <> 'PROJECT'",
            () => committee.Client.PostAsJsonAsync(
                $"/api/v1/projects/{projectId}/evaluation", new FinalEvaluationRequest(80m)));

        Assert.Equal(HttpStatusCode.InternalServerError, response.StatusCode);
        Assert.False(await _world.DbAsync(db => db.FinalEvaluations.AnyAsync(e => e.ProjectId == projectId)));
        Assert.Equal(ProjectStatus.Active, await _world.DbAsync(
            db => db.Projects.Where(p => p.ProjectId == projectId).Select(p => p.Status).SingleAsync()));
    }
}
