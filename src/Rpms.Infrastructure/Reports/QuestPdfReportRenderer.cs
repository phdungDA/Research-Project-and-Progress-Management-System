using System.Globalization;
using QuestPDF.Fluent;
using QuestPDF.Helpers;
using QuestPDF.Infrastructure;
using Rpms.Application.Reports;
using Rpms.Contracts.Reports;

namespace Rpms.Infrastructure.Reports;

/// <summary>The PDF of a report (SRS 8.3), drawn with QuestPDF under its free Community licence.</summary>
public sealed class QuestPdfReportRenderer : IReportPdfRenderer
{
    static QuestPdfReportRenderer() => QuestPDF.Settings.License = LicenseType.Community;

    public byte[] Render(AggregateReportResponse report, DateTime generatedAtUtc)
    {
        var f = report.Filters;
        return Document.Create(document => document.Page(page =>
        {
            page.Size(PageSizes.A4.Landscape());
            page.Margin(28);
            page.DefaultTextStyle(t => t.FontSize(9));

            page.Header().Column(column =>
            {
                column.Item().Text("RPMS — Research report").FontSize(16).SemiBold();
                column.Item().Text($"Period {f.From:yyyy-MM-dd} to {f.To:yyyy-MM-dd}"
                    + (f.OrgId is { } org ? $" · unit {org}" : string.Empty)
                    + (f.CallId is { } call ? $" · call {call}" : string.Empty)
                    + (f.ResearchField is { } field ? $" · {field}" : string.Empty)
                    + $" · generated {generatedAtUtc:yyyy-MM-dd HH:mm} UTC").FontColor(Colors.Grey.Darken1);
            });

            page.Content().PaddingVertical(8).Column(column =>
            {
                column.Spacing(10);
                var k = report.Kpis;
                column.Item().Table(table =>
                {
                    table.ColumnsDefinition(c => { for (var i = 0; i < 6; i++) { c.RelativeColumn(); } });
                    foreach (var (label, value) in new[]
                    {
                        ("Proposal volume", k.ProposalVolume.ToString(CultureInfo.InvariantCulture)),
                        ("Approval rate", Percent(k.ApprovalRate)),
                        ("Active projects", k.ActiveProjects.ToString(CultureInfo.InvariantCulture)),
                        ("Budget utilisation", Percent(k.BudgetUtilisation)),
                        ("Milestone completion", Percent(k.MilestoneCompletion)),
                        ("Overdue milestones", k.OverdueMilestones.ToString(CultureInfo.InvariantCulture)),
                    })
                    {
                        table.Cell().Border(0.5f).Padding(5).Column(card =>
                        {
                            card.Item().Text(label).FontColor(Colors.Grey.Darken1);
                            card.Item().Text(value).FontSize(14).SemiBold();
                        });
                    }
                });

                column.Item().Text("Summary by unit").FontSize(11).SemiBold();
                column.Item().Table(table =>
                {
                    var hasDraft = report.Total.DraftCancelled is not null;
                    table.ColumnsDefinition(c =>
                    {
                        c.RelativeColumn(1.4f);
                        for (var i = 0; i < (hasDraft ? 10 : 9); i++) { c.RelativeColumn(); }
                    });
                    string[] headers = ["Unit", "Submitted", "Approved", "Rejected", "Approval %", "Active", "Planned", "Actual",
                        "Utilisation %", "Overdue", .. hasDraft ? new[] { "Draft/Cancelled" } : []];
                    table.Header(h => { foreach (var text in headers) { h.Cell().Background(Colors.Grey.Lighten3).Padding(3).Text(text).SemiBold(); } });
                    foreach (var r in report.ByOrganisation.Append(report.Total))
                    {
                        var bold = r.OrgId == 0;
                        string[] cells = [r.OrgCode, r.Submitted.ToString(CultureInfo.InvariantCulture),
                            r.Approved.ToString(CultureInfo.InvariantCulture), r.Rejected.ToString(CultureInfo.InvariantCulture),
                            Percent(r.ApprovalRate), r.ActiveProjects.ToString(CultureInfo.InvariantCulture), Money(r.Planned),
                            Money(r.Actual), Percent(r.Utilisation), r.Overdue.ToString(CultureInfo.InvariantCulture),
                            .. hasDraft ? new[] { (r.DraftCancelled ?? 0).ToString(CultureInfo.InvariantCulture) } : []];
                        foreach (var text in cells)
                        {
                            var cell = table.Cell().BorderBottom(0.25f).Padding(3).Text(text);
                            if (bold) { cell.SemiBold(); }
                        }
                    }
                });

                column.Item().Text("Planned against actual spending by category").FontSize(11).SemiBold();
                column.Item().Table(table =>
                {
                    table.ColumnsDefinition(c => { c.RelativeColumn(2); c.RelativeColumn(); c.RelativeColumn(); });
                    table.Header(h => { foreach (var text in new[] { "Category", "Planned", "Actual" }) { h.Cell().Background(Colors.Grey.Lighten3).Padding(3).Text(text).SemiBold(); } });
                    foreach (var r in report.PlannedVsActual)
                    {
                        table.Cell().Padding(3).Text(r.Category);
                        table.Cell().Padding(3).Text(Money(r.Planned));
                        table.Cell().Padding(3).Text(Money(r.Actual));
                    }
                });

                column.Item().Text("Approved spending by month").FontSize(11).SemiBold();
                column.Item().Table(table =>
                {
                    table.ColumnsDefinition(c => { c.RelativeColumn(); c.RelativeColumn(); });
                    table.Header(h => { foreach (var text in new[] { "Month", "Actual" }) { h.Cell().Background(Colors.Grey.Lighten3).Padding(3).Text(text).SemiBold(); } });
                    foreach (var r in report.MonthlyExpenditure)
                    {
                        table.Cell().Padding(3).Text(r.Month);
                        table.Cell().Padding(3).Text(Money(r.Actual));
                    }
                });
            });

            page.Footer().AlignCenter().Text(text =>
            {
                text.Span("Page ");
                text.CurrentPageNumber();
                text.Span(" of ");
                text.TotalPages();
            });
        })).GeneratePdf();
    }

    private static string Percent(decimal? value) =>
        value is { } v ? v.ToString("0.##", CultureInfo.InvariantCulture) : "N/A";

    private static string Money(decimal value) => value.ToString("#,0.##", CultureInfo.InvariantCulture);
}
