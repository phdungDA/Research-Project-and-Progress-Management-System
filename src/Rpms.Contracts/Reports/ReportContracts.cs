using Rpms.Contracts.Common;

namespace Rpms.Contracts.Reports;

/// <summary>
/// Filters of GET /api/v1/reports/aggregate (SRS 8.1). <c>From</c> and <c>To</c> (yyyy-MM-dd, Vietnam time, both days
/// included) default to the last 12 months; <c>OrgId</c> includes the sub-units of that unit.
/// </summary>
public class ReportQuery
{
    public DateOnly? From { get; set; }

    public DateOnly? To { get; set; }

    public int? OrgId { get; set; }

    public int? CallId { get; set; }

    /// <summary>NATURAL_SCIENCES, ENGINEERING_TECHNOLOGY, MEDICAL_HEALTH_SCIENCES, AGRICULTURAL_SCIENCES, SOCIAL_SCIENCES or HUMANITIES.</summary>
    public string? ResearchField { get; set; }

    /// <summary>Adds the "Draft/Cancelled" column to the summary table (SRS 8.1).</summary>
    public bool IncludeDraftCancelled { get; set; }
}

/// <summary>Query of GET /api/v1/reports/export: the filters of the aggregate plus the file format.</summary>
public sealed class ReportExportQuery : ReportQuery
{
    /// <summary>json, xml, csv or pdf.</summary>
    public string Format { get; set; } = "json";
}

/// <summary>
/// Query of GET /api/v1/reports/drilldown: the filters plus the indicator that was clicked. <c>Category</c>,
/// <c>Month</c> and <c>Status</c> narrow the list to the chart column or table cell that was clicked.
/// </summary>
public sealed class DrilldownQuery : ReportQuery
{
    public const string ProposalVolume = "proposalVolume";
    public const string ApprovalRate = "approvalRate";
    public const string ActiveProjects = "activeProjects";
    public const string BudgetUtilisation = "budgetUtilisation";
    public const string MilestoneCompletion = "milestoneCompletion";
    public const string OverdueMilestones = "overdueMilestones";
    public const string PlannedVsActual = "plannedVsActual";

    public static readonly IReadOnlyList<string> Metrics =
    [
        ProposalVolume, ApprovalRate, ActiveProjects, BudgetUtilisation, MilestoneCompletion, OverdueMilestones,
        PlannedVsActual,
    ];

    public string Metric { get; set; } = ProposalVolume;

    /// <summary>Budget category (PERSONNEL…) for budgetUtilisation and plannedVsActual.</summary>
    public string? Category { get; set; }

    /// <summary>Month yyyy-MM of plannedVsActual.</summary>
    public string? Month { get; set; }

    /// <summary>Status of the rows: a proposal, decision outcome, project, milestone or expense status.</summary>
    public string? Status { get; set; }

    public int Page { get; set; } = 1;

    public int PageSize { get; set; } = ListQuery.DefaultPageSize;
}

public sealed record ReportFilters(DateOnly From, DateOnly To, int? OrgId, int? CallId, string? ResearchField);

/// <summary>
/// The seven indicators (SRS 8.2). A ratio is null when its denominator is zero (WPF shows "N/A"). Indicator 07 is the
/// pair of series <c>PlannedVsActual</c> and <c>MonthlyExpenditure</c> of <see cref="AggregateReportResponse"/>.
/// </summary>
public sealed record ReportKpis(
    int ProposalVolume,
    decimal? ApprovalRate,
    int ActiveProjects,
    decimal? BudgetUtilisation,
    decimal? MilestoneCompletion,
    int OverdueMilestones);

/// <summary>One row of the summary table; <c>OrgId</c> is 0 on the grand total row.</summary>
public sealed record OrganisationReportRow(
    int OrgId,
    string OrgCode,
    int Submitted,
    int Approved,
    int Rejected,
    decimal? ApprovalRate,
    int ActiveProjects,
    decimal Planned,
    decimal Actual,
    decimal? Utilisation,
    int Overdue,
    int? DraftCancelled);

/// <summary>Stacked bar: proposals of one unit in one status.</summary>
public sealed record ProposalStatusCount(int OrgId, string OrgCode, string Status, int Count);

/// <summary>Donut: decisions by outcome (APPROVED, REJECTED, REVISION_REQUIRED).</summary>
public sealed record DecisionOutcomeCount(string Outcome, int Count);

/// <summary>Grouped column: planned against approved spending of one budget category.</summary>
public sealed record CategoryPlannedActual(string Category, decimal Planned, decimal Actual);

/// <summary>Line: approved spending of one month (yyyy-MM).</summary>
public sealed record MonthlyExpenditure(string Month, decimal Actual);

/// <summary>Response of GET /api/v1/reports/aggregate (SRS 8.3).</summary>
public sealed record AggregateReportResponse(
    ReportFilters Filters,
    ReportKpis Kpis,
    IReadOnlyList<OrganisationReportRow> ByOrganisation,
    OrganisationReportRow Total,
    IReadOnlyList<ProposalStatusCount> ProposalsByStatus,
    IReadOnlyList<DecisionOutcomeCount> DecisionOutcomes,
    IReadOnlyList<CategoryPlannedActual> PlannedVsActual,
    IReadOnlyList<MonthlyExpenditure> MonthlyExpenditure);

/// <summary>
/// One detail record of a drill-down. <c>Kind</c> is PROPOSAL, PROJECT, MILESTONE or EXPENSE; <c>ProjectId</c> is
/// set for the kinds that belong to a project, so the source record can be opened.
/// </summary>
public sealed record DrilldownRow(
    string Kind,
    int Id,
    int? ProjectId,
    string Code,
    string Title,
    string? OrgCode,
    string Status,
    DateOnly? Date,
    decimal? Amount);

/// <summary>A generated report file (the controller sends it as a download).</summary>
public sealed record ReportFile(byte[] Content, string ContentType, string FileName);
