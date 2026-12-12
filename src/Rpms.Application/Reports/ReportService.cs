using FluentValidation;
using FluentValidation.Results;
using Microsoft.EntityFrameworkCore;
using Rpms.Application.Common;
using Rpms.Contracts.Common;
using Rpms.Contracts.Reports;
using Rpms.Domain;
using Rpms.Domain.Enums;
using Rpms.Domain.Projects;
using Rpms.Domain.Proposals;

namespace Rpms.Application.Reports;

/// <summary>
/// The formulas of SRS 8.2. Every figure is a SQL aggregate (GROUP BY); only the small grouped results are read into
/// memory. Dates use Vietnam time and include both boundary days (SRS 8.1). The caller's scope follows SRS 4.4: the
/// Research Office, the Committee and the Admin see everything, a PI only the projects they are a member of.
/// </summary>
public sealed partial class ReportService(
    IRpmsDbContext db,
    ICurrentUser user,
    IReportPdfRenderer pdf,
    TimeProvider clock) : IReportService
{
    private static readonly TimeSpan VietnamOffset = TimeSpan.FromHours(7);

    private static readonly ProjectStatus[] SpendingStatuses = [ProjectStatus.Active, ProjectStatus.Evaluated, ProjectStatus.Closed];

    /// <summary>The filters of one request, resolved: default dates, the UTC window and the units that count.</summary>
    private sealed record Ctx(
        DateOnly From,
        DateOnly To,
        DateTime FromUtc,
        DateTime ToUtcExclusive,
        DateOnly Today,
        IReadOnlyList<int>? OrgIds,
        int? CallId,
        ResearchField? Field,
        ReportFilters Filters);

    public async Task<AggregateReportResponse> AggregateAsync(ReportQuery query, CancellationToken ct)
    {
        var c = await ResolveAsync(query, ct);

        var volume = await ProposalVolumeAsync(c, ct);
        var decisions = await DecisionsAsync(c, ct);
        var activeProjects = await CountByOrgAsync(
            Projects(c).Where(p => p.Status == ProjectStatus.Active && p.StartDate <= c.To && p.EndDate >= c.From)
                .GroupBy(p => p.OrgId).Select(g => new OrgCount(g.Key, g.Count())), ct);
        var overdue = await OverdueAsync(c, ct);
        var money = await MoneyAsync(c, ct);
        var milestones = await MilestoneCompletionAsync(c, ct);
        var draftCancelled = query.IncludeDraftCancelled ? await DraftCancelledAsync(c, ct) : null;

        var orgIds = volume.ByOrgStatus.Select(r => r.OrgId)
            .Concat(decisions.ByOrgOutcome.Select(r => r.OrgId))
            .Concat(activeProjects.Keys).Concat(overdue.Keys).Concat(money.PlannedByOrg.Keys).Concat(money.ActualByOrg.Keys)
            .Concat((IEnumerable<int>?)draftCancelled?.Keys ?? [])
            .Distinct().ToList();
        var codes = await db.Organisations.AsNoTracking().Where(o => orgIds.Contains(o.OrgId))
            .ToDictionaryAsync(o => o.OrgId, o => o.Code, ct);

        var rows = orgIds
            .Select(id =>
            {
                var submitted = volume.ByOrgStatus.Where(r => r.OrgId == id).Sum(r => r.Count);
                var approved = decisions.ByOrgOutcome.Where(r => r.OrgId == id && r.Outcome == DecisionOutcome.Approved).Sum(r => r.Count);
                var rejected = decisions.ByOrgOutcome.Where(r => r.OrgId == id && r.Outcome == DecisionOutcome.Rejected).Sum(r => r.Count);
                var planned = money.PlannedByOrg.GetValueOrDefault(id);
                var actual = money.ActualByOrg.GetValueOrDefault(id);
                return new OrganisationReportRow(
                    id, codes.GetValueOrDefault(id, $"#{id}"), submitted, approved, rejected, Ratio(approved, approved + rejected),
                    activeProjects.GetValueOrDefault(id), planned, actual, Ratio(actual, planned), overdue.GetValueOrDefault(id),
                    draftCancelled?.GetValueOrDefault(id) ?? (draftCancelled is null ? null : 0));
            })
            .OrderBy(r => r.OrgCode, StringComparer.Ordinal)
            .ToList();

        var total = new OrganisationReportRow(
            0, "TOTAL", rows.Sum(r => r.Submitted), rows.Sum(r => r.Approved), rows.Sum(r => r.Rejected),
            Ratio(rows.Sum(r => r.Approved), rows.Sum(r => r.Approved) + rows.Sum(r => r.Rejected)),
            rows.Sum(r => r.ActiveProjects), rows.Sum(r => r.Planned), rows.Sum(r => r.Actual),
            Ratio(rows.Sum(r => r.Actual), rows.Sum(r => r.Planned)), rows.Sum(r => r.Overdue),
            draftCancelled is null ? null : rows.Sum(r => r.DraftCancelled ?? 0));

        var kpis = new ReportKpis(
            total.Submitted, total.ApprovalRate, total.ActiveProjects, total.Utilisation,
            Ratio(milestones.Done, milestones.Due), total.Overdue);

        var statusRows = volume.ByOrgStatus
            .Select(r => new ProposalStatusCount(r.OrgId, codes.GetValueOrDefault(r.OrgId, $"#{r.OrgId}"), EnumText.ToApi(r.Status), r.Count))
            .OrderBy(r => r.OrgCode, StringComparer.Ordinal).ThenBy(r => r.Status, StringComparer.Ordinal).ToList();

        var outcomes = decisions.ByOutcome
            .Select(r => new DecisionOutcomeCount(EnumText.ToApi(r.Outcome), r.Count))
            .OrderBy(r => r.Outcome, StringComparer.Ordinal).ToList();

        return new AggregateReportResponse(
            c.Filters, kpis, rows, total, statusRows, outcomes, money.PlannedVsActual, money.Monthly);
    }

    // ---- Filters and scope ----

    private async Task<Ctx> ResolveAsync(ReportQuery query, CancellationToken ct)
    {
        var today = Today();
        var to = query.To ?? today;
        var from = query.From ?? to.AddMonths(-12);
        if (from > to)
        {
            throw new ValidationException([new ValidationFailure("from", "'From' must not be after 'To'.")]);
        }

        IReadOnlyList<int>? orgIds = null;
        if (query.OrgId is { } orgId)
        {
            orgIds = await UnitAndSubUnitsAsync(orgId, ct);
        }

        EnumText.TryParse<ResearchField>(query.ResearchField, out var field);
        ResearchField? fieldFilter = query.ResearchField is null ? null : field;

        // >= from 00:00 and < (to + 1 day) 00:00 in Vietnam time, converted to UTC (SRS 8.1).
        var fromUtc = DateTime.SpecifyKind(from.ToDateTime(TimeOnly.MinValue) - VietnamOffset, DateTimeKind.Utc);
        var toUtc = DateTime.SpecifyKind(to.AddDays(1).ToDateTime(TimeOnly.MinValue) - VietnamOffset, DateTimeKind.Utc);
        var filters = new ReportFilters(
            from, to, query.OrgId, query.CallId, fieldFilter is { } f ? EnumText.ToApi(f) : null);
        return new Ctx(from, to, fromUtc, toUtc, today, orgIds, query.CallId, fieldFilter, filters);
    }

    private DateOnly Today() => DateOnly.FromDateTime(clock.GetUtcNow().ToOffset(VietnamOffset).DateTime);

    private async Task<IReadOnlyList<int>> UnitAndSubUnitsAsync(int orgId, CancellationToken ct)
    {
        var units = await db.Organisations.AsNoTracking().Select(o => new { o.OrgId, o.ParentOrgId }).ToListAsync(ct);
        if (units.All(u => u.OrgId != orgId))
        {
            throw new NotFoundException("Organisation", orgId);
        }

        var result = new List<int> { orgId };
        for (var i = 0; i < result.Count; i++)
        {
            result.AddRange(units.Where(u => u.ParentOrgId == result[i]).Select(u => u.OrgId).Except(result));
        }

        return result;
    }

    private bool SeesEverything =>
        user.IsInRole(Roles.ResearchOffice) || user.IsInRole(Roles.Committee) || user.IsInRole(Roles.Admin);

    /// <summary>Proposals in the caller's scope with the unit, call and field filters (no date, no status).</summary>
    private IQueryable<Proposal> Proposals(Ctx c)
    {
        var proposals = db.Proposals.AsNoTracking();
        if (!SeesEverything)
        {
            var userId = user.UserId;
            proposals = proposals.Where(p => p.Members.Any(m => m.Researcher!.UserId == userId));
        }

        if (c.OrgIds is { } orgIds)
        {
            proposals = proposals.Where(p => orgIds.Contains(p.OrgId));
        }

        if (c.CallId is { } callId)
        {
            proposals = proposals.Where(p => p.CallId == callId);
        }

        if (c.Field is { } field)
        {
            proposals = proposals.Where(p => p.ResearchField == field);
        }

        return proposals;
    }

    /// <summary>Projects in the caller's scope with the same filters (no date, no status).</summary>
    private IQueryable<Project> Projects(Ctx c)
    {
        var projects = db.Projects.AsNoTracking();
        if (!SeesEverything)
        {
            var userId = user.UserId;
            projects = projects.Where(p => p.Proposal!.Members.Any(m => m.Researcher!.UserId == userId));
        }

        if (c.OrgIds is { } orgIds)
        {
            projects = projects.Where(p => orgIds.Contains(p.OrgId));
        }

        if (c.CallId is { } callId)
        {
            projects = projects.Where(p => p.Proposal!.CallId == callId);
        }

        if (c.Field is { } field)
        {
            projects = projects.Where(p => p.Proposal!.ResearchField == field);
        }

        return projects;
    }

    /// <summary>The projects whose budget and spending count: ACTIVE, EVALUATED or CLOSED and overlapping [from, to].</summary>
    private IQueryable<int> SpendingProjectIds(Ctx c) =>
        Projects(c).Where(p => SpendingStatuses.Contains(p.Status) && p.StartDate <= c.To && p.EndDate >= c.From)
            .Select(p => p.ProjectId);

    private static decimal? Ratio(decimal numerator, decimal denominator) =>
        denominator == 0 ? null : decimal.Round(numerator * 100m / denominator, 2);

    // ---- Aggregates ----

    private sealed record OrgCount(int OrgId, int Count);

    private sealed record OrgStatusCount(int OrgId, ProposalStatus Status, int Count);

    private sealed record OrgOutcomeCount(int OrgId, DecisionOutcome Outcome, int Count);

    private sealed record OutcomeCount(DecisionOutcome Outcome, int Count);

    private sealed record OrgAmount(int OrgId, decimal Amount);

    private static async Task<Dictionary<int, int>> CountByOrgAsync(IQueryable<OrgCount> query, CancellationToken ct) =>
        (await query.ToListAsync(ct)).ToDictionary(r => r.OrgId, r => r.Count);

    private static async Task<Dictionary<int, decimal>> SumByOrgAsync(IQueryable<OrgAmount> query, CancellationToken ct) =>
        (await query.ToListAsync(ct)).ToDictionary(r => r.OrgId, r => r.Amount);

    /// <summary>Indicator 01: submitted proposals (not DRAFT, not CANCELLED) by submitted_at, by unit and status.</summary>
    private IQueryable<Proposal> VolumeQuery(Ctx c) =>
        Proposals(c).Where(p => p.Status != ProposalStatus.Draft && p.Status != ProposalStatus.Cancelled
            && p.SubmittedAt >= c.FromUtc && p.SubmittedAt < c.ToUtcExclusive);

    private async Task<(List<OrgStatusCount> ByOrgStatus, int Total)> ProposalVolumeAsync(Ctx c, CancellationToken ct)
    {
        var rows = await VolumeQuery(c)
            .GroupBy(p => new { p.OrgId, p.Status })
            .Select(g => new OrgStatusCount(g.Key.OrgId, g.Key.Status, g.Count()))
            .ToListAsync(ct);
        return (rows, rows.Sum(r => r.Count));
    }

    private async Task<(List<OrgOutcomeCount> ByOrgOutcome, List<OutcomeCount> ByOutcome)> DecisionsAsync(
        Ctx c, CancellationToken ct)
    {
        // The decisions of the filtered proposals by decided_at (indicator 02 and the donut).
        var proposals = Proposals(c).Where(p => p.Status != ProposalStatus.Draft && p.Status != ProposalStatus.Cancelled);
        var decisions = from d in db.Decisions.AsNoTracking()
                        join p in proposals on d.ProposalId equals p.ProposalId
                        where d.DecidedAt >= c.FromUtc && d.DecidedAt < c.ToUtcExclusive
                        select new { p.OrgId, d.Outcome };
        var byOrg = await decisions
            .GroupBy(d => new { d.OrgId, d.Outcome })
            .Select(g => new OrgOutcomeCount(g.Key.OrgId, g.Key.Outcome, g.Count()))
            .ToListAsync(ct);
        var byOutcome = byOrg.GroupBy(r => r.Outcome).Select(g => new OutcomeCount(g.Key, g.Sum(r => r.Count))).ToList();
        return (byOrg, byOutcome);
    }

    /// <summary>Indicator 06: a snapshot at today's date, so the date filter does not apply.</summary>
    private Task<Dictionary<int, int>> OverdueAsync(Ctx c, CancellationToken ct) =>
        CountByOrgAsync(OverdueQuery(c).GroupBy(m => m.Project!.OrgId).Select(g => new OrgCount(g.Key, g.Count())), ct);

    private IQueryable<Rpms.Domain.Milestones.Milestone> OverdueQuery(Ctx c)
    {
        var projectIds = Projects(c).Where(p => p.Status == ProjectStatus.Active).Select(p => p.ProjectId);
        return db.Milestones.AsNoTracking()
            .Where(m => projectIds.Contains(m.ProjectId) && m.DueDate < c.Today && m.Status != MilestoneStatus.Completed);
    }

    private async Task<Dictionary<int, int>> DraftCancelledAsync(Ctx c, CancellationToken ct) =>
        await CountByOrgAsync(
            Proposals(c).Where(p => (p.Status == ProposalStatus.Draft || p.Status == ProposalStatus.Cancelled)
                    && p.CreatedAt >= c.FromUtc && p.CreatedAt < c.ToUtcExclusive)
                .GroupBy(p => p.OrgId).Select(g => new OrgCount(g.Key, g.Count())), ct);

    /// <summary>Indicator 05: due milestones up to D = min(to, today) on projects that are not CANCELLED.</summary>
    private IQueryable<Rpms.Domain.Milestones.Milestone> DueMilestones(Ctx c)
    {
        var due = c.To < c.Today ? c.To : c.Today;
        var projectIds = Projects(c)
            .Where(p => p.Status != ProjectStatus.Cancelled && p.StartDate <= c.To && p.EndDate >= c.From)
            .Select(p => p.ProjectId);
        return db.Milestones.AsNoTracking().Where(m => projectIds.Contains(m.ProjectId) && m.DueDate <= due);
    }

    private async Task<(int Due, int Done)> MilestoneCompletionAsync(Ctx c, CancellationToken ct)
    {
        var counts = await DueMilestones(c)
            .GroupBy(m => m.Status == MilestoneStatus.Completed)
            .Select(g => new { Completed = g.Key, Count = g.Count() })
            .ToListAsync(ct);
        var done = counts.Where(r => r.Completed).Sum(r => r.Count);
        return (counts.Sum(r => r.Count), done);
    }

    private sealed record Money(
        Dictionary<int, decimal> PlannedByOrg,
        Dictionary<int, decimal> ActualByOrg,
        List<CategoryPlannedActual> PlannedVsActual,
        List<MonthlyExpenditure> Monthly);

    /// <summary>Indicators 04 and 07: planned amounts and APPROVED spending of the spending projects.</summary>
    private async Task<Money> MoneyAsync(Ctx c, CancellationToken ct)
    {
        var projectIds = SpendingProjectIds(c);
        var approved = db.Expenses.AsNoTracking()
            .Where(e => e.Status == ExpenseStatus.Approved && projectIds.Contains(e.Budget!.ProjectId));
        var budgets = db.Budgets.AsNoTracking().Where(b => projectIds.Contains(b.ProjectId));

        var plannedByOrg = await SumByOrgAsync(
            budgets.GroupBy(b => b.Project!.OrgId).Select(g => new OrgAmount(g.Key, g.Sum(b => b.PlannedAmount))), ct);

        // Indicator 04 is cumulative up to the "to" date.
        var actualByOrg = await SumByOrgAsync(
            approved.Where(e => e.ExpenseDate <= c.To)
                .GroupBy(e => e.Budget!.Project!.OrgId).Select(g => new OrgAmount(g.Key, g.Sum(e => e.Amount))), ct);

        var planned = await budgets.GroupBy(b => b.Category)
            .Select(g => new { Category = g.Key, Amount = g.Sum(b => b.PlannedAmount) }).ToListAsync(ct);
        var inRange = approved.Where(e => e.ExpenseDate >= c.From && e.ExpenseDate <= c.To);
        var actual = await inRange.GroupBy(e => e.Budget!.Category)
            .Select(g => new { Category = g.Key, Amount = g.Sum(e => e.Amount) }).ToListAsync(ct);

        var categories = planned.Select(r => r.Category).Concat(actual.Select(r => r.Category)).Distinct()
            .OrderBy(category => (int)category)
            .Select(category => new CategoryPlannedActual(
                EnumText.ToApi(category),
                planned.Where(r => r.Category == category).Sum(r => r.Amount),
                actual.Where(r => r.Category == category).Sum(r => r.Amount)))
            .ToList();

        var months = await inRange.GroupBy(e => new { e.ExpenseDate.Year, e.ExpenseDate.Month })
            .Select(g => new { g.Key.Year, g.Key.Month, Amount = g.Sum(e => e.Amount) }).ToListAsync(ct);
        var monthly = months.OrderBy(r => r.Year).ThenBy(r => r.Month)
            .Select(r => new MonthlyExpenditure($"{r.Year:0000}-{r.Month:00}", r.Amount)).ToList();

        return new Money(plannedByOrg, actualByOrg, categories, monthly);
    }
}
