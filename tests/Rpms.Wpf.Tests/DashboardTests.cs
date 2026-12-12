using System.ComponentModel;
using System.Net;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using Rpms.Contracts.Calls;
using Rpms.Contracts.Common;
using Rpms.Contracts.Organisations;
using Rpms.Contracts.Reports;
using Rpms.Wpf.Dashboard;
using Rpms.Wpf.Shell;

namespace Rpms.Wpf.Tests;

public sealed class DashboardTests
{
    private static readonly OrganisationReportRow Fit = new(2, "FIT", 11, 6, 2, 75m, 3, 1_350_000_000m, 558_225_000m, 41.35m, 2, null);

    private static AggregateReportResponse Report(
        ReportKpis? kpis = null, IReadOnlyList<OrganisationReportRow>? rows = null, int? draftCancelled = null)
    {
        rows ??= [Fit];
        var total = new OrganisationReportRow(0, "TOTAL", rows.Sum(r => r.Submitted), rows.Sum(r => r.Approved), rows.Sum(r => r.Rejected),
            75m, rows.Sum(r => r.ActiveProjects), rows.Sum(r => r.Planned), rows.Sum(r => r.Actual), 41.35m, rows.Sum(r => r.Overdue), draftCancelled);
        return new AggregateReportResponse(
            new ReportFilters(new DateOnly(2026, 1, 1), new DateOnly(2026, 12, 31), null, null, null),
            kpis ?? new ReportKpis(11, 75m, 3, 41.35m, 80m, 2),
            rows, total,
            [new(2, "FIT", "APPROVED", 6), new(2, "FIT", "REJECTED", 2), new(2, "FIT", "UNDER_REVIEW", 3)],
            [new("APPROVED", 6), new("REJECTED", 2), new("REVISION_REQUIRED", 1)],
            [new("PERSONNEL", 700_000_000m, 312_000_000m), new("EQUIPMENT", 650_000_000m, 246_225_000m)],
            [new("2026-01", 42_500_000m), new("2026-02", 51_000_000m), new("2026-03", 20_000_000m)]);
    }

    private static PagedResult<DrilldownRow> Drill(int page = 1, int total = 45) => PagedResult<DrilldownRow>.Create(
        [new("MILESTONE", 7, 3, "M2", "Prototype", "FIT", "IN_PROGRESS", new DateOnly(2026, 3, 1), null)], page, 20, total);

    internal static FakeApi Api(Func<HttpRequestMessage, HttpResponseMessage?>? custom = null, AggregateReportResponse? report = null) =>
        new((r, _) =>
        {
            if (custom?.Invoke(r) is { } response)
            {
                return response;
            }

            var path = r.RequestUri!.AbsolutePath;
            return path.EndsWith("/reports/aggregate") ? FakeApi.Ok(report ?? Report())
                : path.EndsWith("/reports/drilldown") ? FakeApi.Ok(Drill())
                : path.EndsWith("/reports/export") ? Export(r.RequestUri!.Query)
                : path.EndsWith("/organisations") ? FakeApi.Ok(PagedResult<OrganisationResponse>.Create(
                    [new(2, null, "FIT", "Faculty of IT", "FACULTY", true), new(1, null, "BIO", "Biology", "FACULTY", true)], 1, 100, 2))
                : path.EndsWith("/calls") ? FakeApi.Ok(PagedResult<CallSummaryResponse>.Create(
                    [new(9, "CALL-2026", "Annual call", 2026, new DateOnly(2026, 1, 1), new DateOnly(2026, 3, 1), 1m, "PUBLISHED", DateTime.UtcNow)], 1, 100, 1))
                : new HttpResponseMessage(HttpStatusCode.NotFound);
        });

    private static HttpResponseMessage Export(string query)
    {
        var response = new HttpResponseMessage(HttpStatusCode.OK) { Content = new ByteArrayContent([0x25, 0x50, 0x44, 0x46]) };
        response.Content.Headers.ContentType = new MediaTypeHeaderValue("application/pdf");
        response.Content.Headers.ContentDisposition = new ContentDispositionHeaderValue("attachment") { FileName = "rpms-report-20260101-20261231.pdf" };
        return response;
    }

    private static string[] ErrorsOf(INotifyDataErrorInfo vm, string property) => vm.GetErrors(property).Cast<string>().ToArray();

    // ---- ApiClient ----

    [Fact]
    public async Task The_report_calls_use_the_endpoints_of_the_catalogue_and_the_export_returns_the_server_file_name()
    {
        var api = Api();

        await api.Client.GetReportAsync("from=2026-01-01&to=2026-12-31&orgId=2");
        await api.Client.GetDrilldownAsync("metric=overdueMilestones&page=2");
        var (content, name) = await api.Client.ExportReportAsync("orgId=2", "pdf");
        await api.Client.GetOrganisationsAsync();
        await api.Client.GetCallsAsync();

        Assert.Equal(
            ["GET reports/aggregate?from=2026-01-01&to=2026-12-31&orgId=2", "GET reports/drilldown?metric=overdueMilestones&page=2",
             "GET reports/export?orgId=2&format=pdf", "GET organisations?pageSize=100", "GET calls?pageSize=100"],
            api.Calls);
        Assert.Equal([0x25, 0x50, 0x44, 0x46], content.Select(b => (int)b));
        Assert.Equal("rpms-report-20260101-20261231.pdf", name);
    }

    // ---- indicators, table and charts ----

    [Fact]
    public async Task The_report_fills_the_cards_the_table_and_the_four_charts()
    {
        var api = Api();
        var vm = new DashboardViewModel(api.Client);

        await vm.RefreshCommand.ExecuteAsync(null);

        Assert.Equal(("11", "75 %", "3", "41.35 %", "80 %", "2"),
            (vm.ProposalVolumeText, vm.ApprovalRateText, vm.ActiveProjectsText, vm.BudgetUtilisationText, vm.MilestoneCompletionText, vm.OverdueText));
        Assert.True(vm.HasOverdue);
        Assert.Equal(["FIT", "TOTAL"], vm.Rows.Select(r => r.OrgCode));
        Assert.Equal(new DateTime(2026, 1, 1), vm.FromDate); // the effective range is shown in the pickers
        Assert.Equal(["APPROVED", "REJECTED", "UNDER_REVIEW"], vm.StackedSeries.Select(s => s.Name));
        Assert.Equal(["APPROVED", "REJECTED", "REVISION_REQUIRED"], vm.DonutSeries.Select(s => s.Name));
        Assert.Equal(["Planned", "Actual"], vm.ColumnSeries.Select(s => s.Name));
        Assert.Single(vm.LineSeries);
        Assert.Equal(3, vm.LineXAxes[0].Labels!.Count);
        Assert.False(vm.HasDraftCancelled);
    }

    [Fact]
    public async Task A_null_ratio_is_shown_as_N_A_and_the_draft_column_follows_the_report()
    {
        var empty = Report(new ReportKpis(0, null, 0, null, null, 0), [Fit with { DraftCancelled = 4 }], draftCancelled: 4);
        var vm = new DashboardViewModel(Api(report: empty).Client);

        await vm.RefreshCommand.ExecuteAsync(null);

        Assert.Equal(("N/A", "N/A", "N/A"), (vm.ApprovalRateText, vm.BudgetUtilisationText, vm.MilestoneCompletionText));
        Assert.False(vm.HasOverdue);
        Assert.True(vm.HasDraftCancelled);
    }

    [Fact]
    public async Task Filters_are_sent_to_the_API_and_the_lists_are_loaded_once()
    {
        var api = Api();
        var vm = new DashboardViewModel(api.Client);
        await vm.RefreshCommand.ExecuteAsync(null);
        Assert.Equal(["All units", "BIO · Biology", "FIT · Faculty of IT"], vm.Units.Select(u => u.Label));

        vm.FromDate = new DateTime(2026, 2, 1);
        vm.ToDate = new DateTime(2026, 6, 30);
        vm.Unit = vm.Units.Single(u => u.Value == "2");
        vm.Call = vm.Calls.Single(c => c.Value == "9");
        vm.Field = vm.Fields.Single(f => f.Value == "HUMANITIES");
        vm.IncludeDraftCancelled = true;
        await vm.RefreshCommand.ExecuteAsync(null);

        var last = api.Calls.Last();
        Assert.Equal(
            "GET reports/aggregate?from=2026-02-01&to=2026-06-30&orgId=2&callId=9&researchField=HUMANITIES&includeDraftCancelled=true", last);
        Assert.Single(api.Calls, c => c.StartsWith("GET organisations"));
        Assert.Single(api.Calls, c => c.StartsWith("GET calls"));
    }

    [Fact]
    public async Task A_range_that_ends_before_it_starts_is_stopped_on_the_client()
    {
        var api = Api();
        var vm = new DashboardViewModel(api.Client);
        await vm.RefreshCommand.ExecuteAsync(null);
        var reports = api.Calls.Count(c => c.StartsWith("GET reports"));

        vm.FromDate = new DateTime(2026, 5, 1);
        vm.ToDate = new DateTime(2026, 4, 1);
        await vm.RefreshCommand.ExecuteAsync(null);

        Assert.NotEmpty(ErrorsOf(vm, nameof(vm.ToDate)));
        Assert.Equal(reports, api.Calls.Count(c => c.StartsWith("GET reports")));
        vm.ToDate = new DateTime(2026, 6, 1);
        Assert.Empty(ErrorsOf(vm, nameof(vm.ToDate)));
    }

    [Fact]
    public async Task API_field_errors_show_next_to_the_filter_and_in_the_message_line()
    {
        var api = Api(r => r.RequestUri!.AbsolutePath.EndsWith("/reports/aggregate")
            ? FakeApi.Problem(HttpStatusCode.BadRequest, "ERR_VALIDATION", "Invalid",
                new Dictionary<string, string[]> { ["researchField"] = ["'Research Field' is not a known research field."] })
            : null);
        var vm = new DashboardViewModel(api.Client);

        await vm.RefreshCommand.ExecuteAsync(null);

        Assert.True(vm.IsError);
        Assert.Equal(["'Research Field' is not a known research field."], ErrorsOf(vm, nameof(vm.Field)));
    }

    // ---- drill-down ----

    [Fact]
    public async Task A_card_click_asks_for_the_records_of_that_indicator()
    {
        var api = Api();
        var vm = new DashboardViewModel(api.Client);
        await vm.RefreshCommand.ExecuteAsync(null);

        await vm.DrillIndicatorCommand.ExecuteAsync("overdueMilestones");

        Assert.True(vm.HasDrill);
        Assert.Equal("Overdue milestones", vm.DrillTitle);
        Assert.EndsWith("metric=overdueMilestones&page=1&pageSize=20", api.Calls.Last());
        Assert.Single(vm.DrillRows);
        Assert.Equal((1, 3, 45), (vm.DrillPage, vm.DrillTotalPages, vm.DrillTotalCount));
        Assert.Equal("Page 1 of 3 · 45 records", vm.DrillPageText);
    }

    [Fact]
    public async Task A_table_cell_drills_into_its_unit_and_status_and_the_total_row_into_all_units()
    {
        var api = Api();
        var vm = new DashboardViewModel(api.Client);
        await vm.RefreshCommand.ExecuteAsync(null);
        vm.Unit = vm.Units.Single(u => u.Value == "1"); // the filter says BIO, the clicked row says FIT

        await vm.DrillTableCellAsync(Fit, "Approved");
        var fit = api.Calls.Last();
        await vm.DrillTableCellAsync(vm.Rows[^1], "Overdue");
        var total = api.Calls.Last();
        await vm.DrillTableCellAsync(Fit, "Unit");

        Assert.Contains("orgId=2", fit);
        Assert.DoesNotContain("orgId=1", fit);
        Assert.Contains("metric=approvalRate", fit);
        Assert.Contains("status=APPROVED", fit);
        Assert.Contains("orgId=1", total); // "all units" keeps the unit filter
        Assert.Contains("metric=overdueMilestones", total);
        Assert.Equal(total, api.Calls.Last()); // the "Unit" column drills nowhere
    }

    [Fact]
    public async Task Chart_clicks_and_paging_use_the_same_drill_down_call()
    {
        var api = Api();
        var vm = new DashboardViewModel(api.Client);
        await vm.RefreshCommand.ExecuteAsync(null);

        await vm.DrillAsync(new DrillRequest("Approved spending · PERSONNEL", "plannedVsActual", Category: "PERSONNEL"));
        Assert.Contains("metric=plannedVsActual", api.Calls.Last());
        Assert.Contains("category=PERSONNEL", api.Calls.Last());

        await vm.DrillAsync(new DrillRequest("Approved spending · 2026-02", "plannedVsActual", Month: "2026-02"));
        Assert.Contains("month=2026-02", api.Calls.Last());

        await vm.DrillNextCommand.ExecuteAsync(null);
        Assert.Contains("page=2", api.Calls.Last());
        vm.CloseDrillCommand.Execute(null);
        Assert.False(vm.HasDrill);
        Assert.Empty(vm.DrillRows);
    }

    [Fact]
    public async Task Reloading_keeps_the_open_drill_down_up_to_date()
    {
        var api = Api();
        var vm = new DashboardViewModel(api.Client);
        await vm.RefreshCommand.ExecuteAsync(null);
        await vm.DrillIndicatorCommand.ExecuteAsync("activeProjects");

        vm.Field = vm.Fields.Single(f => f.Value == "HUMANITIES");
        await vm.RefreshCommand.ExecuteAsync(null);

        Assert.Contains("researchField=HUMANITIES", api.Calls.Last());
        Assert.Contains("metric=activeProjects", api.Calls.Last());
    }

    // ---- export ----

    [Fact]
    public async Task Export_saves_the_file_where_the_user_chose()
    {
        var path = Path.Combine(Path.GetTempPath(), $"{Guid.NewGuid():N}.pdf");
        string? suggested = null;
        try
        {
            var api = Api();
            var vm = new DashboardViewModel(api.Client, (name, extension) => { suggested = $"{name}|{extension}"; return path; });
            await vm.RefreshCommand.ExecuteAsync(null);

            await vm.ExportCommand.ExecuteAsync("PDF");

            Assert.EndsWith("&format=pdf", api.Calls.Last());
            Assert.Equal("rpms-report-20260101-20261231.pdf|pdf", suggested);
            Assert.Equal([0x25, 0x50, 0x44, 0x46], (await File.ReadAllBytesAsync(path)).Select(b => (int)b));
            Assert.False(vm.IsError);
        }
        finally
        {
            File.Delete(path);
        }
    }

    [Fact]
    public async Task Cancelling_the_save_dialog_writes_nothing()
    {
        var vm = new DashboardViewModel(Api().Client, (_, _) => null);
        await vm.RefreshCommand.ExecuteAsync(null);

        await vm.ExportCommand.ExecuteAsync("csv");

        Assert.Equal("Export cancelled.", vm.Message);
    }

    [Fact]
    public async Task An_export_error_from_the_API_is_shown()
    {
        var api = Api(r => r.RequestUri!.AbsolutePath.EndsWith("/reports/export")
            ? FakeApi.Problem(HttpStatusCode.Forbidden, "ERR_FORBIDDEN_RESOURCE", "No access.")
            : null);
        var vm = new DashboardViewModel(api.Client, (_, _) => throw new InvalidOperationException("dialog must not open"));
        await vm.RefreshCommand.ExecuteAsync(null);

        await vm.ExportCommand.ExecuteAsync("xml");

        Assert.True(vm.IsError);
        Assert.Equal("No access.", vm.Message);
    }

    // ---- the menu ----

    [Fact]
    public void SCR_08_is_in_the_menu_of_PI_Office_Committee_and_Admin_only()
    {
        var screen = ScreenCatalog.All.Single(s => s.Id == "SCR-08");

        Assert.All(new[] { "ROLE_PI", "ROLE_RO", "ROLE_COM", "ROLE_ADM" }, role => Assert.True(screen.IsVisibleTo([role])));
        Assert.All(new[] { "ROLE_RES", "ROLE_REV" }, role => Assert.False(screen.IsVisibleTo([role])));
        Assert.IsType<DashboardViewModel>(screen.CreateViewModel(Api().Client, FakeApi.User("ROLE_RO")));
    }
}
