using Microsoft.EntityFrameworkCore;
using Rpms.Application.Common;
using Rpms.Application.Milestones;
using Rpms.Contracts.Budgets;
using Rpms.Domain;
using Rpms.Domain.Budgets;
using Rpms.Domain.Enums;

namespace Rpms.Application.Budgets;

/// <summary>Budget lines of a project, one per category (SRS 5.1 #12, 6.2 BR-03 (4), BR-10 (3)).</summary>
public sealed class BudgetService(IRpmsDbContext db, ICurrentUser user, IRecordAccessService access) : IBudgetService
{
    public async Task<ProjectBudgetResponse> GetAsync(int projectId, CancellationToken ct)
    {
        await db.EnsureCanViewProjectAsync(access, user, projectId, ct);
        return await ReadAsync(projectId, ct);
    }

    public async Task<ProjectBudgetResponse> UpdateAsync(
        int projectId, UpdateBudgetsRequest request, CancellationToken ct)
    {
        if (!await db.Projects.AnyAsync(p => p.ProjectId == projectId, ct))
        {
            throw new NotFoundException("Project", projectId);
        }

        await access.EnsureProjectPiAsync(projectId, ct);

        await using var transaction = await db.Database.BeginTransactionAsync(ct);

        // Write lock on the project row until commit, so the status and the spending read below cannot change
        // under this edit. Expense approval (BR-03 (5)) has to take the same lock.
        await db.Projects.Where(p => p.ProjectId == projectId)
            .ExecuteUpdateAsync(u => u.SetProperty(p => p.Status, p => p.Status), ct);
        await db.EnsureProjectActiveAsync(projectId, ct);

        var planned = request.Lines.ToDictionary(
            l => Enum.Parse<BudgetCategory>(l.Category, ignoreCase: true), l => l.PlannedAmount);
        var approved = await ApprovedBudgetAsync(projectId, ct);
        if (planned.Values.Sum() > approved)
        {
            throw new BusinessRuleException(ErrorCodes.BudgetExceeded,
                $"The planned amounts must not exceed the approved budget {approved:0.##}.");
        }

        var budgets = await db.Budgets.Where(b => b.ProjectId == projectId).ToListAsync(ct);
        var spent = await SpentByBudgetAsync(projectId, ct);
        foreach (var budget in budgets)
        {
            var amount = planned.GetValueOrDefault(budget.Category);
            if (amount < spent.GetValueOrDefault(budget.BudgetId))
            {
                throw new BusinessRuleException(ErrorCodes.BudgetBelowSpent,
                    $"{EnumText.ToApi(budget.Category)} cannot be below the {spent[budget.BudgetId]:0.##} already spent.");
            }
        }

        // A line that is left out is removed; one that expenses refer to stays with nothing allocated.
        var used = await db.Expenses.Where(e => e.Budget!.ProjectId == projectId)
            .Select(e => e.BudgetId).Distinct().ToListAsync(ct);
        foreach (var budget in budgets)
        {
            if (planned.TryGetValue(budget.Category, out var amount))
            {
                budget.PlannedAmount = amount;
            }
            else if (used.Contains(budget.BudgetId))
            {
                budget.PlannedAmount = 0;
            }
            else
            {
                db.Budgets.Remove(budget);
            }
        }

        db.Budgets.AddRange(planned
            .Where(line => budgets.All(b => b.Category != line.Key))
            .Select(line => new Budget { ProjectId = projectId, Category = line.Key, PlannedAmount = line.Value }));

        await db.SaveChangesAsync(ct);
        await transaction.CommitAsync(ct);
        return await ReadAsync(projectId, ct);
    }

    private async Task<ProjectBudgetResponse> ReadAsync(int projectId, CancellationToken ct)
    {
        var budgets = await db.Budgets.AsNoTracking().Where(b => b.ProjectId == projectId).ToListAsync(ct);
        var spent = await SpentByBudgetAsync(projectId, ct);
        var lines = budgets
            .OrderBy(b => b.Category)
            .Select(b => new BudgetLineResponse(
                b.BudgetId,
                EnumText.ToApi(b.Category),
                b.PlannedAmount,
                spent.GetValueOrDefault(b.BudgetId),
                b.PlannedAmount - spent.GetValueOrDefault(b.BudgetId)))
            .ToList();

        return new ProjectBudgetResponse(
            projectId,
            await ApprovedBudgetAsync(projectId, ct),
            lines.Sum(l => l.PlannedAmount),
            lines.Sum(l => l.SpentAmount),
            lines);
    }

    /// <summary>The approved budget lives on the APPROVED decision of the project's proposal (SRS 5.1 #09).</summary>
    private async Task<decimal> ApprovedBudgetAsync(int projectId, CancellationToken ct) =>
        await db.Decisions
            .Where(d => d.Outcome == DecisionOutcome.Approved
                        && db.Projects.Any(p => p.ProjectId == projectId && p.ProposalId == d.ProposalId))
            .Select(d => d.ApprovedBudget)
            .SingleOrDefaultAsync(ct) ?? 0m;

    /// <summary>Sum of the APPROVED expenses per budget line.</summary>
    private Task<Dictionary<int, decimal>> SpentByBudgetAsync(int projectId, CancellationToken ct) =>
        db.Expenses
            .Where(e => e.Budget!.ProjectId == projectId && e.Status == ExpenseStatus.Approved)
            .GroupBy(e => e.BudgetId)
            .Select(g => new { BudgetId = g.Key, Amount = g.Sum(e => e.Amount) })
            .ToDictionaryAsync(g => g.BudgetId, g => g.Amount, ct);
}
