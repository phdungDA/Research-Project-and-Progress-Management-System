using System.Net;
using System.Text;
using System.Text.Json;
using System.Xml.Linq;
using Microsoft.EntityFrameworkCore;
using Rpms.Contracts.Common;
using Rpms.Contracts.Reports;
using Rpms.Domain;
using Rpms.Domain.Decisions;
using Rpms.Domain.Enums;
using Rpms.Domain.Expenses;
using Rpms.Tests.Infrastructure;
using Rpms.Tests.Milestones;
using static Rpms.Tests.Reviews.ModuleBWorld;

namespace Rpms.Tests.Reports;

/// <summary>
/// Reports: the 7 formulas of SRS 8.2, the filters and date boundaries of 8.1, scope (4.4), drill-down and export
/// (TC-17 and the report rows of the permission matrix).
/// </summary>
public class ReportsEndpointsTests(RpmsApiFactory factory) : IClassFixture<RpmsApiFactory>
{
    private readonly ProjectWorld _projects = new(factory);

    private static DateOnly VietnamToday() => DateOnly.FromDateTime(DateTime.UtcNow.AddHours(7));

    /// <summary>All of 2025 up to today, so the default "last 12 months" never hides the fixed test dates.</summary>
    private static string Window => $"from=2025-01-01&to={VietnamToday():yyyy-MM-dd}";

    private static string Url(string path, int orgId, string extra = "") =>
        $"/api/v1/reports/{path}?{Window}&orgId={orgId}{extra}";

    private Task<int> OrgOfAsync(int projectId) =>
        _projects.World.DbAsync(db => db.Projects.Where(p => p.ProjectId == projectId).Select(p => p.OrgId).SingleAsync());

    private Task AddExpenseAsync(int budgetId, int createdBy, decimal amount, ExpenseStatus status, DateOnly date) =>
        _projects.World.DbAsync(db =>
        {
            db.Expenses.Add(new Expense
            {
                BudgetId = budgetId, Description = "Report test", Amount = amount, Status = status,
                ExpenseDate = date, CreatedBy = createdBy,
            });
            return db.SaveChangesAsync();
        });

    private Task AddDecisionAsync(int proposalId, int committeeUserId, DecisionOutcome outcome, DateTime decidedAt) =>
        _projects.World.DbAsync(db =>
        {
            db.Decisions.Add(new Decision
            {
                ProposalId = proposalId, RoundNo = 2, CommitteeUserId = committeeUserId, Outcome = outcome,
                DecidedAt = decidedAt,
            });
            return db.SaveChangesAsync();
        });

    /// <summary>
    /// One project in its own faculty: 2 submitted proposals (1 approved, 1 rejected), a draft and a cancelled one,
    /// approved spending 6,000,000 + 3,000,000 of 90,000,000 planned (plus a pending and a rejected expense), and
    /// milestones M1 (completed), M2 (overdue) and M3 (not due yet).
    /// </summary>
    private async Task<(ProjectWorld.Setup S, int OrgId)> ScenarioAsync()
    {
        var s = await _projects.ProjectAsync();
        var org = await OrgOfAsync(s.ProjectId);
        var world = _projects.World;

        await AddExpenseAsync(s.PersonnelId, s.Pi.UserId, 6_000_000m, ExpenseStatus.Approved, new DateOnly(2025, 3, 15));
        await AddExpenseAsync(s.EquipmentId, s.Pi.UserId, 3_000_000m, ExpenseStatus.Approved, new DateOnly(2025, 4, 10));
        await AddExpenseAsync(s.PersonnelId, s.Pi.UserId, 5_000_000m, ExpenseStatus.PendingRo, new DateOnly(2025, 4, 11));
        await AddExpenseAsync(s.PersonnelId, s.Pi.UserId, 1_000_000m, ExpenseStatus.Rejected, new DateOnly(2025, 4, 12));

        await _projects.MilestoneAsync(s.ProjectId, "M1", 100, new DateOnly(2025, 2, 1));
        await _projects.MilestoneAsync(s.ProjectId, "M2", 20, new DateOnly(2025, 3, 1));
        await _projects.MilestoneAsync(s.ProjectId, "M3", 0, new DateOnly(2098, 6, 30));

        var rejected = await world.ProposalAsync(s.CallId, org, s.Pi.ResearcherId, ProposalStatus.Rejected);
        await AddDecisionAsync(rejected, s.Committee.UserId, DecisionOutcome.Rejected, DateTime.UtcNow);
        await world.ProposalAsync(s.CallId, org, s.Pi.ResearcherId, ProposalStatus.Draft);
        await world.ProposalAsync(s.CallId, org, s.Pi.ResearcherId, ProposalStatus.Cancelled);
        return (s, org);
    }

    private async Task<AggregateReportResponse> AggregateAsync(HttpClient client, int orgId, string extra = "") =>
        await ReadAsync<AggregateReportResponse>(await client.GetAsync(Url("aggregate", orgId, extra)));

    private async Task<HttpClient> OfficeAsync() => (await _projects.World.AccountAsync(Roles.ResearchOffice)).Client;

    // ---- aggregate: the 7 formulas ----

    [Fact]
    public async Task The_indicators_follow_the_formulas_of_SRS_8_2()
    {
        var (_, org) = await ScenarioAsync();

        var report = await AggregateAsync(await OfficeAsync(), org);

        Assert.Equal(2, report.Kpis.ProposalVolume); // 01: the draft and the cancelled proposal are left out
        Assert.Equal(50m, report.Kpis.ApprovalRate); // 02: 1 approved / (1 approved + 1 rejected)
        Assert.Equal(1, report.Kpis.ActiveProjects); // 03
        Assert.Equal(10m, report.Kpis.BudgetUtilisation); // 04: (6M + 3M approved) / 90M planned
        Assert.Equal(50m, report.Kpis.MilestoneCompletion); // 05: M1 of the 2 due milestones
        Assert.Equal(1, report.Kpis.OverdueMilestones); // 06: M2

        var row = Assert.Single(report.ByOrganisation); // table by unit and its grand total
        Assert.Equal((org, 2, 1, 1, 50m, 1), (row.OrgId, row.Submitted, row.Approved, row.Rejected, row.ApprovalRate, row.ActiveProjects));
        Assert.Equal((90_000_000m, 9_000_000m, 10m, 1), (row.Planned, row.Actual, row.Utilisation, row.Overdue));
        Assert.Null(row.DraftCancelled);
        Assert.Equal(("TOTAL", 2, 9_000_000m), (report.Total.OrgCode, report.Total.Submitted, report.Total.Actual));

        Assert.Equal( // 07: planned against actual by category and the monthly series
            [("PERSONNEL", 60_000_000m, 6_000_000m), ("EQUIPMENT", 30_000_000m, 3_000_000m)],
            report.PlannedVsActual.Select(c => (c.Category, c.Planned, c.Actual)));
        Assert.Equal([("2025-03", 6_000_000m), ("2025-04", 3_000_000m)], report.MonthlyExpenditure.Select(m => (m.Month, m.Actual)));

        Assert.Equal( // the data of the stacked bar and the donut
            [("APPROVED", 1), ("REJECTED", 1)], report.ProposalsByStatus.Select(r => (r.Status, r.Count)));
        Assert.Equal([("APPROVED", 1), ("REJECTED", 1)], report.DecisionOutcomes.Select(o => (o.Outcome, o.Count)));
        Assert.Equal(org, report.Filters.OrgId);
    }

    [Fact]
    public async Task Ratios_with_a_zero_denominator_are_null_and_counts_are_zero()
    {
        var empty = await _projects.World.UnitAsync();

        var report = await AggregateAsync(await OfficeAsync(), empty);

        Assert.Equal(new ReportKpis(0, null, 0, null, null, 0), report.Kpis);
        Assert.Empty(report.ByOrganisation);
        Assert.Null(report.Total.ApprovalRate);
        Assert.Null(report.Total.Utilisation);
        Assert.Empty(report.PlannedVsActual);
        Assert.Empty(report.MonthlyExpenditure);
    }

    [Fact]
    public async Task Approving_an_expense_raises_the_utilisation_by_exactly_amount_over_total_budget() // TC-17
    {
        var (s, org) = await ScenarioAsync();
        var office = await OfficeAsync();
        var before = (await AggregateAsync(office, org)).Kpis.BudgetUtilisation;

        await AddExpenseAsync(s.PersonnelId, s.Pi.UserId, 4_500_000m, ExpenseStatus.Approved, new DateOnly(2025, 5, 5));
        var after = (await AggregateAsync(office, org)).Kpis.BudgetUtilisation;

        Assert.Equal(before + 4_500_000m * 100m / 90_000_000m, after); // 10.00 + 5.00
    }

    [Fact]
    public async Task Spending_counts_up_to_the_to_date_and_months_only_inside_the_range()
    {
        var (_, org) = await ScenarioAsync();
        var office = await OfficeAsync();

        var report = await ReadAsync<AggregateReportResponse>(
            await office.GetAsync($"/api/v1/reports/aggregate?from=2025-04-01&to=2025-04-30&orgId={org}"));

        Assert.Equal(10m, report.Kpis.BudgetUtilisation); // cumulative: 9M of 90M although March is before "from"
        Assert.Equal([("2025-04", 3_000_000m)], report.MonthlyExpenditure.Select(m => (m.Month, m.Actual)));
        Assert.Equal(3_000_000m, report.PlannedVsActual.Single(c => c.Category == "EQUIPMENT").Actual);
        Assert.Equal(0m, report.PlannedVsActual.Single(c => c.Category == "PERSONNEL").Actual);
        Assert.Equal(0, report.Kpis.ProposalVolume); // proposals were submitted now, not in April 2025
        Assert.Equal(1, report.Kpis.OverdueMilestones); // the overdue indicator ignores the date filter
        Assert.Equal(50m, report.Kpis.MilestoneCompletion); // D = 2025-04-30: M1 and M2 are due, only M1 is completed
    }

    // ---- filters and boundaries ----

    [Fact]
    public async Task Filters_by_call_field_and_unit_with_sub_units_are_combined_with_AND()
    {
        var (s, org) = await ScenarioAsync();
        var other = await _projects.ProjectAsync();
        var otherOrg = await OrgOfAsync(other.ProjectId);
        var office = await OfficeAsync();

        Assert.Equal(1, (await AggregateAsync(office, org, $"&callId={s.CallId}")).Kpis.ActiveProjects);
        Assert.Equal(0, (await AggregateAsync(office, org, $"&callId={other.CallId}")).Kpis.ActiveProjects);
        Assert.Equal(1, (await AggregateAsync(office, org, "&researchField=ENGINEERING_TECHNOLOGY")).Kpis.ActiveProjects);
        Assert.Equal(0, (await AggregateAsync(office, org, "&researchField=HUMANITIES")).Kpis.ActiveProjects);
        Assert.Equal("ENGINEERING_TECHNOLOGY", (await AggregateAsync(office, org, "&researchField=engineering_technology")).Filters.ResearchField);

        await _projects.World.DbAsync(db => db.Organisations.Where(o => o.OrgId == otherOrg)
            .ExecuteUpdateAsync(u => u.SetProperty(o => o.ParentOrgId, org)));
        var withChild = await AggregateAsync(office, org);
        Assert.Equal(2, withChild.Kpis.ActiveProjects);
        Assert.Equal(2, withChild.ByOrganisation.Count);
    }

    [Fact]
    public async Task Dates_use_Vietnam_time_and_include_both_boundary_days()
    {
        var s = await _projects.ProjectAsync();
        var org = await OrgOfAsync(s.ProjectId);
        var office = await OfficeAsync();
        // 2025-06-30 17:30 UTC is 2025-07-01 00:30 in Vietnam.
        await _projects.World.DbAsync(db => db.Proposals.Where(p => p.OrgId == org)
            .ExecuteUpdateAsync(u => u.SetProperty(p => p.SubmittedAt, new DateTime(2025, 6, 30, 17, 30, 0, DateTimeKind.Utc))));

        async Task<int> VolumeAsync(string from, string to) => (await ReadAsync<AggregateReportResponse>(
            await office.GetAsync($"/api/v1/reports/aggregate?from={from}&to={to}&orgId={org}"))).Kpis.ProposalVolume;

        Assert.Equal(1, await VolumeAsync("2025-07-01", "2025-07-01"));
        Assert.Equal(0, await VolumeAsync("2025-06-30", "2025-06-30"));
        Assert.Equal(1, await VolumeAsync("2025-06-30", "2025-07-01"));
    }

    [Fact]
    public async Task The_default_range_is_the_last_12_months()
    {
        var empty = await _projects.World.UnitAsync();

        var report = await ReadAsync<AggregateReportResponse>(
            await (await OfficeAsync()).GetAsync($"/api/v1/reports/aggregate?orgId={empty}"));

        Assert.Equal(VietnamToday(), report.Filters.To);
        Assert.Equal(VietnamToday().AddMonths(-12), report.Filters.From);
    }

    [Fact]
    public async Task Bad_filters_are_400_and_an_unknown_unit_is_404()
    {
        var office = await OfficeAsync();

        await AssertValidationAsync(await office.GetAsync("/api/v1/reports/aggregate?from=2025-05-01&to=2025-04-01"), "to");
        await AssertValidationAsync(await office.GetAsync("/api/v1/reports/aggregate?researchField=MAGIC"), "researchField");
        await AssertValidationAsync(await office.GetAsync("/api/v1/reports/aggregate?orgId=-1"), "orgId");
        await AssertValidationAsync(await office.GetAsync("/api/v1/reports/aggregate?from=2099-01-01"), "from");
        await AssertProblemAsync(await office.GetAsync("/api/v1/reports/aggregate?orgId=999999"),
            HttpStatusCode.NotFound, ErrorCodes.NotFound);
    }

    [Fact]
    public async Task The_draft_and_cancelled_column_appears_only_when_asked_for()
    {
        var (_, org) = await ScenarioAsync();
        var office = await OfficeAsync();

        var without = await AggregateAsync(office, org);
        var with = await AggregateAsync(office, org, "&includeDraftCancelled=true");

        Assert.Null(without.ByOrganisation[0].DraftCancelled);
        Assert.Equal(2, with.ByOrganisation[0].DraftCancelled);
        Assert.Equal(2, with.Total.DraftCancelled);
        Assert.Equal(2, with.Kpis.ProposalVolume); // they still do not count in the volume
    }

    // ---- scope and permissions (SRS 4.4) ----

    [Fact]
    public async Task A_PI_sees_only_the_projects_they_belong_to_and_the_office_committee_and_admin_see_all()
    {
        var (s, org) = await ScenarioAsync();
        var other = await _projects.ProjectAsync();
        var otherOrg = await OrgOfAsync(other.ProjectId);
        var world = _projects.World;

        var own = await ReadAsync<AggregateReportResponse>(await s.Pi.Client.GetAsync($"/api/v1/reports/aggregate?{Window}"));
        Assert.Equal(org, Assert.Single(own.ByOrganisation).OrgId);
        Assert.Equal(1, own.Kpis.ActiveProjects);
        Assert.Equal(10m, own.Kpis.BudgetUtilisation);

        var foreign = await AggregateAsync(s.Pi.Client, otherOrg);
        Assert.Equal(new ReportKpis(0, null, 0, null, null, 0), foreign.Kpis);
        var drill = await ReadAsync<PagedResult<DrilldownRow>>(
            await s.Pi.Client.GetAsync(Url("drilldown", otherOrg, "&metric=activeProjects")));
        Assert.Empty(drill.Items);

        foreach (var role in new[] { Roles.ResearchOffice, Roles.Committee, Roles.Admin })
        {
            var account = await world.AccountAsync(role);
            Assert.Equal(1, (await AggregateAsync(account.Client, otherOrg)).Kpis.ActiveProjects);
        }
    }

    [Fact]
    public async Task Roles_without_the_dashboard_get_403_and_a_missing_token_401()
    {
        var s = await _projects.ProjectAsync();
        var org = await OrgOfAsync(s.ProjectId);
        var reviewer = await _projects.World.ReviewerAsync(org);
        var researcher = s.Member.Client;

        foreach (var client in new[] { reviewer.Client, researcher })
        {
            foreach (var path in new[] { "aggregate", "drilldown", "export" })
            {
                Assert.Equal(HttpStatusCode.Forbidden, (await client.GetAsync(Url(path, org))).StatusCode);
            }
        }

        using var anonymous = factory.CreateClient();
        Assert.Equal(HttpStatusCode.Unauthorized, (await anonymous.GetAsync(Url("aggregate", org))).StatusCode);
    }

    // ---- drill-down ----

    private async Task<PagedResult<DrilldownRow>> DrillAsync(HttpClient client, int orgId, string metric, string extra = "") =>
        await ReadAsync<PagedResult<DrilldownRow>>(await client.GetAsync(Url("drilldown", orgId, $"&metric={metric}{extra}")));

    [Fact]
    public async Task Each_metric_lists_the_records_behind_its_figure()
    {
        var (s, org) = await ScenarioAsync();
        var office = await OfficeAsync();

        var proposals = await DrillAsync(office, org, "proposalVolume");
        Assert.Equal(2, proposals.TotalCount);
        Assert.All(proposals.Items, r => Assert.Equal("PROPOSAL", r.Kind));
        Assert.Equal(["REJECTED"], (await DrillAsync(office, org, "proposalVolume", "&status=REJECTED")).Items.Select(r => r.Status));

        var decisions = await DrillAsync(office, org, "approvalRate");
        Assert.Equal(["APPROVED", "REJECTED"], decisions.Items.Select(r => r.Status).Order());
        Assert.Single((await DrillAsync(office, org, "approvalRate", "&status=APPROVED")).Items);

        var project = Assert.Single((await DrillAsync(office, org, "activeProjects")).Items);
        Assert.Equal(("PROJECT", s.ProjectId, s.ProjectId), (project.Kind, project.Id, project.ProjectId));

        var spent = await DrillAsync(office, org, "budgetUtilisation");
        Assert.Equal([3_000_000m, 6_000_000m], spent.Items.Select(r => r.Amount!.Value).Order());
        Assert.All(spent.Items, r => Assert.Equal(("EXPENSE", "APPROVED", s.ProjectId), (r.Kind, r.Status, r.ProjectId)));
        Assert.Equal([6_000_000m], (await DrillAsync(office, org, "plannedVsActual", "&category=PERSONNEL")).Items.Select(r => r.Amount!.Value));
        Assert.Equal([3_000_000m], (await DrillAsync(office, org, "plannedVsActual", "&month=2025-04")).Items.Select(r => r.Amount!.Value));

        var due = await DrillAsync(office, org, "milestoneCompletion");
        Assert.Equal(["M1", "M2"], due.Items.Select(r => r.Code));
        Assert.Equal(["M1"], (await DrillAsync(office, org, "milestoneCompletion", "&status=COMPLETED")).Items.Select(r => r.Code));

        var overdue = Assert.Single((await DrillAsync(office, org, "overdueMilestones")).Items);
        Assert.Equal(("MILESTONE", "M2", s.ProjectId), (overdue.Kind, overdue.Code, overdue.ProjectId));
    }

    [Fact]
    public async Task Drill_down_pages_and_rejects_unknown_metrics_and_bad_values()
    {
        var (_, org) = await ScenarioAsync();
        var office = await OfficeAsync();

        var page = await DrillAsync(office, org, "proposalVolume", "&page=2&pageSize=1");
        Assert.Equal((2, 1, 2, 2), (page.Page, page.PageSize, page.TotalCount, page.TotalPages));
        Assert.Single(page.Items);

        await AssertValidationAsync(await office.GetAsync(Url("drilldown", org, "&metric=nothing")), "metric");
        await AssertValidationAsync(await office.GetAsync(Url("drilldown", org, "&metric=plannedVsActual&category=FOOD")), "category");
        await AssertValidationAsync(await office.GetAsync(Url("drilldown", org, "&metric=plannedVsActual&month=April")), "month");
        await AssertValidationAsync(await office.GetAsync(Url("drilldown", org, "&pageSize=1000")), "pageSize");
    }

    // ---- export ----

    private static async Task<(HttpResponseMessage Response, byte[] Bytes)> ExportAsync(HttpClient client, int orgId, string format)
    {
        var response = await client.GetAsync(Url("export", orgId, $"&format={format}"));
        return (response, await response.Content.ReadAsByteArrayAsync());
    }

    [Fact]
    public async Task Export_json_is_the_aggregate_as_a_download()
    {
        var (_, org) = await ScenarioAsync();
        var office = await OfficeAsync();

        var (response, bytes) = await ExportAsync(office, org, "json");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal("application/json", response.Content.Headers.ContentType!.MediaType);
        Assert.EndsWith(".json", response.Content.Headers.ContentDisposition!.FileName);
        var report = JsonSerializer.Deserialize<AggregateReportResponse>(bytes, JsonSerializerOptions.Web)!;
        // Records hold lists, so the two reports are compared as JSON text.
        Assert.Equal(JsonSerializer.Serialize(await AggregateAsync(office, org)), JsonSerializer.Serialize(report));
    }

    [Fact]
    public async Task Export_xml_has_the_filters_the_kpis_and_the_table()
    {
        var (_, org) = await ScenarioAsync();

        var (response, bytes) = await ExportAsync(await OfficeAsync(), org, "xml");

        Assert.Equal("application/xml", response.Content.Headers.ContentType!.MediaType);
        Assert.EndsWith(".xml", response.Content.Headers.ContentDisposition!.FileName);
        var report = XDocument.Parse(Encoding.UTF8.GetString(bytes)).Root!;
        Assert.Equal("report", report.Name.LocalName);
        Assert.Equal("2", report.Element("kpis")!.Element("proposalVolume")!.Value);
        Assert.Equal("10", report.Element("kpis")!.Element("budgetUtilisation")!.Value);
        Assert.Equal(org.ToString(), report.Element("filters")!.Element("orgId")!.Value);
        Assert.Single(report.Element("byOrganisation")!.Elements("organisation"));
        Assert.Equal("TOTAL", report.Element("total")!.Attribute("orgCode")!.Value);
    }

    [Fact]
    public async Task Export_csv_lists_the_indicators_the_table_and_marks_null_ratios()
    {
        var (_, org) = await ScenarioAsync();
        var empty = await _projects.World.UnitAsync();
        var office = await OfficeAsync();

        var (response, bytes) = await ExportAsync(office, org, "csv");
        var text = Encoding.UTF8.GetString(bytes).TrimStart('﻿');

        Assert.Equal("text/csv", response.Content.Headers.ContentType!.MediaType);
        Assert.EndsWith(".csv", response.Content.Headers.ContentDisposition!.FileName);
        Assert.Contains("proposalVolume,2\r\n", text);
        Assert.Contains("budgetUtilisation,10\r\n", text);
        Assert.Contains("orgCode,submitted,approved,rejected,approvalRate,activeProjects,planned,actual,utilisation,overdue", text);
        Assert.Contains("TOTAL,2,1,1,50,1,90000000,9000000,10,1", text);
        Assert.Contains("PERSONNEL,60000000,6000000", text);
        Assert.Contains("2025-03,6000000", text);

        var (_, emptyBytes) = await ExportAsync(office, empty, "csv");
        Assert.Contains("approvalRate,N/A", Encoding.UTF8.GetString(emptyBytes));
    }

    [Fact]
    public async Task Export_pdf_is_a_pdf_file()
    {
        var (_, org) = await ScenarioAsync();

        var (response, bytes) = await ExportAsync(await OfficeAsync(), org, "pdf");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal("application/pdf", response.Content.Headers.ContentType!.MediaType);
        Assert.EndsWith(".pdf", response.Content.Headers.ContentDisposition!.FileName);
        Assert.Equal("%PDF-", Encoding.ASCII.GetString(bytes, 0, 5));
        Assert.True(bytes.Length > 1_000);
    }

    [Fact]
    public async Task Export_rejects_an_unknown_format_and_follows_the_scope_of_the_caller()
    {
        var (s, org) = await ScenarioAsync();
        var other = await _projects.ProjectAsync();
        var otherOrg = await OrgOfAsync(other.ProjectId);

        await AssertValidationAsync(await (await OfficeAsync()).GetAsync(Url("export", org, "&format=docx")), "format");

        var (_, bytes) = await ExportAsync(s.Pi.Client, otherOrg, "json"); // not the PI's project
        var report = JsonSerializer.Deserialize<AggregateReportResponse>(bytes, JsonSerializerOptions.Web)!;
        Assert.Equal(0, report.Kpis.ActiveProjects);
        Assert.Empty(report.ByOrganisation);
    }
}
