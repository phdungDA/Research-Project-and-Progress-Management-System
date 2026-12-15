using Rpms.Contracts.Common;
using Rpms.Contracts.Reports;

namespace Rpms.Application.Reports;

/// <summary>SRS chapter 8: the seven indicators, the summary table, the chart data, drill-down and export.</summary>
public interface IReportService
{
    /// <summary>All indicators, the table by unit and the chart data in the caller's scope (SRS 4.4).</summary>
    Task<AggregateReportResponse> AggregateAsync(ReportQuery query, CancellationToken ct);

    /// <summary>The detail records behind one indicator, chart column or table cell.</summary>
    Task<PagedResult<DrilldownRow>> DrilldownAsync(DrilldownQuery query, CancellationToken ct);

    /// <summary>The aggregate report as json, xml, csv or pdf.</summary>
    Task<ReportFile> ExportAsync(ReportExportQuery query, CancellationToken ct);
}

/// <summary>Draws the PDF of a report; implemented in Infrastructure with QuestPDF.</summary>
public interface IReportPdfRenderer
{
    byte[] Render(AggregateReportResponse report, DateTime generatedAtUtc);
}
