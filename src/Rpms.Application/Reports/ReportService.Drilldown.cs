using System.Globalization;
using Microsoft.EntityFrameworkCore;
using Rpms.Application.Common;
using Rpms.Contracts.Common;
using Rpms.Contracts.Reports;
using Rpms.Domain.Enums;
using Rpms.Domain.Expenses;

namespace Rpms.Application.Reports;

public sealed partial class ReportService
{
    public async Task<PagedResult<DrilldownRow>> DrilldownAsync(DrilldownQuery query, CancellationToken ct)
    {
        var c = await ResolveAsync(query, ct);
        return query.Metric.ToLowerInvariant() switch
        {
            "proposalvolume" => await ProposalRowsAsync(c, query, ct),
            "approvalrate" => await DecisionRowsAsync(c, query, ct),
            "activeprojects" => await ProjectRowsAsync(c, query, ct),
            "budgetutilisation" => await ExpenseRowsAsync(
                ApprovedExpenses(c).Where(e => e.ExpenseDate <= c.To), query, ct),
            "plannedvsactual" => await ExpenseRowsAsync(
                ApprovedExpenses(c).Where(e => e.ExpenseDate >= c.From && e.ExpenseDate <= c.To), query, ct),
            "milestonecompletion" => await MilestoneRowsAsync(DueMilestones(c), query, ct),
            "overduemilestones" => await MilestoneRowsAsync(OverdueQuery(c), query, ct),
            _ => throw new InvalidOperationException($"Unknown metric '{query.Metric}'."),
        };
    }

    private DateOnly LocalDate(DateTime utc) => DateOnly.FromDateTime(utc + VietnamOffset);

    private static async Task<PagedResult<DrilldownRow>> PageAsync<T>(
        IQueryable<T> ordered, DrilldownQuery query, Func<T, DrilldownRow> map, CancellationToken ct)
    {
        var total = await ordered.CountAsync(ct);
        var items = await ordered.Skip((query.Page - 1) * query.PageSize).Take(query.PageSize).ToListAsync(ct);
        return PagedResult<DrilldownRow>.Create(items.Select(map).ToList(), query.Page, query.PageSize, total);
    }

    /// <summary>Indicator 01: the submitted proposals; <c>Status</c> narrows to one proposal status.</summary>
    private async Task<PagedResult<DrilldownRow>> ProposalRowsAsync(Ctx c, DrilldownQuery query, CancellationToken ct)
    {
        var proposals = VolumeQuery(c);
        if (EnumText.TryParse<ProposalStatus>(query.Status, out var status))
        {
            proposals = proposals.Where(p => p.Status == status);
        }

        var rows = proposals
            .OrderByDescending(p => p.SubmittedAt).ThenBy(p => p.ProposalId)
            .Select(p => new
            {
                p.ProposalId, CallCode = p.Call!.Code, p.Title, OrgCode = p.Organisation!.Code, p.Status, p.SubmittedAt,
            });
        return await PageAsync(rows, query, r => new DrilldownRow(
            "PROPOSAL", r.ProposalId, null, r.CallCode, r.Title, r.OrgCode, EnumText.ToApi(r.Status),
            r.SubmittedAt is { } at ? LocalDate(at) : null, null), ct);
    }

    /// <summary>Indicator 02 and the donut: the decisions of the period; <c>Status</c> narrows to one outcome.</summary>
    private async Task<PagedResult<DrilldownRow>> DecisionRowsAsync(Ctx c, DrilldownQuery query, CancellationToken ct)
    {
        var proposals = Proposals(c).Where(p => p.Status != ProposalStatus.Draft && p.Status != ProposalStatus.Cancelled);
        var decisions = from d in db.Decisions.AsNoTracking()
                        join p in proposals on d.ProposalId equals p.ProposalId
                        where d.DecidedAt >= c.FromUtc && d.DecidedAt < c.ToUtcExclusive
                        select new
                        {
                            d.DecisionId, p.ProposalId, CallCode = p.Call!.Code, p.Title, OrgCode = p.Organisation!.Code,
                            d.Outcome, d.DecidedAt,
                        };
        if (EnumText.TryParse<DecisionOutcome>(query.Status, out var outcome))
        {
            decisions = decisions.Where(d => d.Outcome == outcome);
        }

        var rows = decisions.OrderByDescending(d => d.DecidedAt).ThenBy(d => d.DecisionId);
        return await PageAsync(rows, query, r => new DrilldownRow(
            "PROPOSAL", r.ProposalId, null, r.CallCode, r.Title, r.OrgCode, EnumText.ToApi(r.Outcome),
            LocalDate(r.DecidedAt), null), ct);
    }

    /// <summary>Indicator 03: the ACTIVE projects overlapping the period.</summary>
    private async Task<PagedResult<DrilldownRow>> ProjectRowsAsync(Ctx c, DrilldownQuery query, CancellationToken ct)
    {
        var rows = Projects(c)
            .Where(p => p.Status == ProjectStatus.Active && p.StartDate <= c.To && p.EndDate >= c.From)
            .OrderBy(p => p.ProjectCode)
            .Select(p => new
            {
                p.ProjectId, p.ProjectCode, p.Proposal!.Title, OrgCode = p.Organisation!.Code, p.Status, p.StartDate,
            });
        return await PageAsync(rows, query, r => new DrilldownRow(
            "PROJECT", r.ProjectId, r.ProjectId, r.ProjectCode, r.Title, r.OrgCode, EnumText.ToApi(r.Status),
            r.StartDate, null), ct);
    }

    /// <summary>The APPROVED expenses of the spending projects (indicators 04 and 07).</summary>
    private IQueryable<Expense> ApprovedExpenses(Ctx c)
    {
        var projectIds = SpendingProjectIds(c);
        return db.Expenses.AsNoTracking()
            .Where(e => e.Status == ExpenseStatus.Approved && projectIds.Contains(e.Budget!.ProjectId));
    }

    private async Task<PagedResult<DrilldownRow>> ExpenseRowsAsync(
        IQueryable<Expense> expenses, DrilldownQuery query, CancellationToken ct)
    {
        if (EnumText.TryParse<BudgetCategory>(query.Category, out var category))
        {
            expenses = expenses.Where(e => e.Budget!.Category == category);
        }

        if (query.Month is { } month
            && DateOnly.TryParseExact(month + "-01", "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var first))
        {
            var next = first.AddMonths(1);
            expenses = expenses.Where(e => e.ExpenseDate >= first && e.ExpenseDate < next);
        }

        var rows = expenses.OrderByDescending(e => e.ExpenseDate).ThenBy(e => e.ExpenseId)
            .Select(e => new
            {
                e.ExpenseId, e.Budget!.ProjectId, e.Budget.Project!.ProjectCode, e.Description,
                OrgCode = e.Budget.Project.Organisation!.Code, e.Status, e.ExpenseDate, e.Amount,
            });
        return await PageAsync(rows, query, r => new DrilldownRow(
            "EXPENSE", r.ExpenseId, r.ProjectId, r.ProjectCode, r.Description, r.OrgCode, EnumText.ToApi(r.Status),
            r.ExpenseDate, r.Amount), ct);
    }

    /// <summary>Indicators 05 and 06: the due or overdue milestones; <c>Status</c> narrows to one milestone status.</summary>
    private async Task<PagedResult<DrilldownRow>> MilestoneRowsAsync(
        IQueryable<Rpms.Domain.Milestones.Milestone> milestones, DrilldownQuery query, CancellationToken ct)
    {
        if (EnumText.TryParse<MilestoneStatus>(query.Status, out var status))
        {
            milestones = milestones.Where(m => m.Status == status);
        }

        var rows = milestones.OrderBy(m => m.DueDate).ThenBy(m => m.MilestoneId)
            .Select(m => new
            {
                m.MilestoneId, m.ProjectId, m.Code, m.Title, OrgCode = m.Project!.Organisation!.Code, m.Status, m.DueDate,
            });
        return await PageAsync(rows, query, r => new DrilldownRow(
            "MILESTONE", r.MilestoneId, r.ProjectId, r.Code, r.Title, r.OrgCode, EnumText.ToApi(r.Status),
            r.DueDate, null), ct);
    }
}
