using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Rpms.Api.Authorization;
using Rpms.Application.Reports;
using Rpms.Contracts.Common;
using Rpms.Contracts.Reports;

namespace Rpms.Api.Controllers;

/// <summary>SRS 7.2 Reports: RO, Committee and Admin see the whole system, a PI only their own projects (SCR-08).</summary>
[ApiController]
[Route("api/v1/reports")]
[Produces("application/json")]
[Authorize(Policy = Policies.ViewDashboard)]
[ProducesResponseType<ProblemDetails>(StatusCodes.Status401Unauthorized)]
[ProducesResponseType<ProblemDetails>(StatusCodes.Status403Forbidden)]
public sealed class ReportsController(IReportService reports) : ControllerBase
{
    /// <summary>The seven indicators, the summary table by unit and the data of the four charts (SRS 8.2, 8.3).</summary>
    [HttpGet("aggregate")]
    [ProducesResponseType<AggregateReportResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> AggregateAsync([FromQuery] ReportQuery query, CancellationToken ct) =>
        Ok(await reports.AggregateAsync(query, ct));

    /// <summary>The detail records behind an indicator, a table cell or a chart column.</summary>
    [HttpGet("drilldown")]
    [ProducesResponseType<PagedResult<DrilldownRow>>(StatusCodes.Status200OK)]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> DrilldownAsync([FromQuery] DrilldownQuery query, CancellationToken ct) =>
        Ok(await reports.DrilldownAsync(query, ct));

    /// <summary>The aggregate report with the same filters as a download: json, xml, csv or pdf.</summary>
    [HttpGet("export")]
    [Produces("application/json", "application/xml", "text/csv", "application/pdf")]
    [ProducesResponseType<FileContentResult>(StatusCodes.Status200OK)]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> ExportAsync([FromQuery] ReportExportQuery query, CancellationToken ct)
    {
        var file = await reports.ExportAsync(query, ct);
        return File(file.Content, file.ContentType, file.FileName);
    }
}
