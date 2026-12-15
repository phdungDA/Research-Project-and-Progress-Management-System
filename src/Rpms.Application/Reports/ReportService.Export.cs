using System.Globalization;
using System.Text;
using System.Text.Json;
using System.Xml;
using System.Xml.Linq;
using Rpms.Contracts.Reports;

namespace Rpms.Application.Reports;

public sealed partial class ReportService
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web) { WriteIndented = true };

    public async Task<ReportFile> ExportAsync(ReportExportQuery query, CancellationToken ct)
    {
        var report = await AggregateAsync(query, ct);
        var name = $"rpms-report-{report.Filters.From:yyyyMMdd}-{report.Filters.To:yyyyMMdd}";
        return query.Format.ToLowerInvariant() switch
        {
            "xml" => new ReportFile(ToXml(report), "application/xml", $"{name}.xml"),
            "csv" => new ReportFile(ToCsv(report), "text/csv", $"{name}.csv"),
            "pdf" => new ReportFile(pdf.Render(report, clock.GetUtcNow().UtcDateTime), "application/pdf", $"{name}.pdf"),
            _ => new ReportFile(JsonSerializer.SerializeToUtf8Bytes(report, JsonOptions), "application/json", $"{name}.json"),
        };
    }

    private static string Num(decimal? value) => value is { } v ? v.ToString("0.##", CultureInfo.InvariantCulture) : "N/A";

    private static string Num(int? value) => value is { } v ? v.ToString(CultureInfo.InvariantCulture) : string.Empty;

    /// <summary>A null ratio is left out of the XML (the report shows "N/A").</summary>
    private static XElement Element(string name, decimal? value) =>
        new(name, value is { } v ? v.ToString("0.##", CultureInfo.InvariantCulture) : null);

    private static byte[] ToXml(AggregateReportResponse report)
    {
        static XElement Row(string name, OrganisationReportRow r) => new(name,
            new XAttribute("orgId", r.OrgId), new XAttribute("orgCode", r.OrgCode),
            new XElement("submitted", r.Submitted), new XElement("approved", r.Approved), new XElement("rejected", r.Rejected),
            r.ApprovalRate is { } rate ? Element("approvalRate", rate) : null,
            new XElement("activeProjects", r.ActiveProjects), Element("planned", r.Planned), Element("actual", r.Actual),
            r.Utilisation is { } utilisation ? Element("utilisation", utilisation) : null,
            new XElement("overdue", r.Overdue),
            r.DraftCancelled is { } dc ? new XElement("draftCancelled", dc) : null);

        var k = report.Kpis;
        var f = report.Filters;
        var document = new XDocument(
            new XDeclaration("1.0", "utf-8", null),
            new XElement("report",
                new XElement("filters",
                    new XElement("from", f.From.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)),
                    new XElement("to", f.To.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)),
                    f.OrgId is { } org ? new XElement("orgId", org) : null,
                    f.CallId is { } call ? new XElement("callId", call) : null,
                    f.ResearchField is { } field ? new XElement("researchField", field) : null),
                new XElement("kpis",
                    new XElement("proposalVolume", k.ProposalVolume),
                    k.ApprovalRate is { } a ? Element("approvalRate", a) : null,
                    new XElement("activeProjects", k.ActiveProjects),
                    k.BudgetUtilisation is { } b ? Element("budgetUtilisation", b) : null,
                    k.MilestoneCompletion is { } m ? Element("milestoneCompletion", m) : null,
                    new XElement("overdueMilestones", k.OverdueMilestones)),
                new XElement("byOrganisation", report.ByOrganisation.Select(r => Row("organisation", r))),
                Row("total", report.Total),
                new XElement("proposalsByStatus", report.ProposalsByStatus.Select(r => new XElement("item",
                    new XAttribute("orgCode", r.OrgCode), new XAttribute("status", r.Status), r.Count))),
                new XElement("decisionOutcomes", report.DecisionOutcomes.Select(r => new XElement("item",
                    new XAttribute("outcome", r.Outcome), r.Count))),
                new XElement("plannedVsActual", report.PlannedVsActual.Select(r => new XElement("category",
                    new XAttribute("name", r.Category), Element("planned", r.Planned), Element("actual", r.Actual)))),
                new XElement("monthlyExpenditure", report.MonthlyExpenditure.Select(r => new XElement("month",
                    new XAttribute("value", r.Month), Element("actual", r.Actual))))));

        using var stream = new MemoryStream();
        using (var writer = XmlWriter.Create(stream, new XmlWriterSettings { Indent = true, Encoding = new UTF8Encoding(false) }))
        {
            document.Save(writer);
        }

        return stream.ToArray();
    }

    /// <summary>One CSV: the seven indicators, then the summary table with its total row. "N/A" marks a null ratio.</summary>
    private static byte[] ToCsv(AggregateReportResponse report)
    {
        var text = new StringBuilder();
        void Line(params string[] cells) => text.Append(string.Join(',', cells.Select(Csv))).Append("\r\n");

        var k = report.Kpis;
        Line("indicator", "value");
        Line("proposalVolume", Num(k.ProposalVolume));
        Line("approvalRate", Num(k.ApprovalRate));
        Line("activeProjects", Num(k.ActiveProjects));
        Line("budgetUtilisation", Num(k.BudgetUtilisation));
        Line("milestoneCompletion", Num(k.MilestoneCompletion));
        Line("overdueMilestones", Num(k.OverdueMilestones));
        Line();

        var hasDraft = report.Total.DraftCancelled is not null;
        Line(["orgCode", "submitted", "approved", "rejected", "approvalRate", "activeProjects", "planned", "actual",
            "utilisation", "overdue", .. hasDraft ? new[] { "draftCancelled" } : []]);
        foreach (var r in report.ByOrganisation.Append(report.Total))
        {
            Line([r.OrgCode, Num(r.Submitted), Num(r.Approved), Num(r.Rejected), Num(r.ApprovalRate), Num(r.ActiveProjects),
                Num(r.Planned), Num(r.Actual), Num(r.Utilisation), Num(r.Overdue), .. hasDraft ? new[] { Num(r.DraftCancelled) } : []]);
        }

        Line();
        Line("category", "planned", "actual");
        foreach (var r in report.PlannedVsActual)
        {
            Line(r.Category, Num(r.Planned), Num(r.Actual));
        }

        Line();
        Line("month", "actual");
        foreach (var r in report.MonthlyExpenditure)
        {
            Line(r.Month, Num(r.Actual));
        }

        return new UTF8Encoding(true).GetPreamble().Concat(Encoding.UTF8.GetBytes(text.ToString())).ToArray();
    }

    /// <summary>Quotes a cell; a cell that starts like a formula is prefixed so a spreadsheet does not run it.</summary>
    private static string Csv(string cell)
    {
        if (cell.Length > 0 && "=+-@\t\r".Contains(cell[0]) && !decimal.TryParse(cell, NumberStyles.Any, CultureInfo.InvariantCulture, out _))
        {
            cell = "'" + cell;
        }

        return cell.IndexOfAny([',', '"', '\r', '\n']) >= 0 ? $"\"{cell.Replace("\"", "\"\"")}\"" : cell;
    }
}
