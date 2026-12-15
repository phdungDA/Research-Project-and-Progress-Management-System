using System.Globalization;
using System.IO;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using LiveChartsCore;
using LiveChartsCore.Kernel;
using LiveChartsCore.SkiaSharpView;
using Rpms.Contracts.Common;
using Rpms.Contracts.Reports;
using Rpms.Wpf.Api;
using Rpms.Wpf.Calls;
using Rpms.Wpf.Execution;

namespace Rpms.Wpf.Dashboard;

/// <summary>What was clicked: the indicator and the narrowing the drill-down sends to the API.</summary>
public sealed record DrillRequest(
    string Title, string Metric, int? OrgId = null, string? Category = null, string? Month = null, string? Status = null);

/// <summary>
/// SCR-08: filters, the seven indicators, the summary table, four LiveCharts2 charts, click-to-drill-down and file
/// export (SRS 8.3). Everything is read from GET /reports/*; WPF only draws it and shows "N/A" for a null ratio.
/// </summary>
public sealed partial class DashboardViewModel : PanelViewModel
{
    public const int DrillPageSize = 20;

    private static readonly StatusOption AllUnits = new("All units", null);
    private static readonly StatusOption AllCalls = new("All calls", null);

    private readonly ApiClient _api;
    private readonly Func<string, string, string?> _pickSavePath;
    private DrillRequest? _drill;
    private int _loadNumber;
    private int _drillNumber;

    [ObservableProperty]
    private DateTime? _fromDate;

    [ObservableProperty]
    private DateTime? _toDate;

    [ObservableProperty]
    private StatusOption _unit = AllUnits;

    [ObservableProperty]
    private StatusOption _call = AllCalls;

    [ObservableProperty]
    private StatusOption _field;

    [ObservableProperty]
    private bool _includeDraftCancelled;

    [ObservableProperty]
    private IReadOnlyList<StatusOption> _units = [AllUnits];

    [ObservableProperty]
    private IReadOnlyList<StatusOption> _calls = [AllCalls];

    [ObservableProperty]
    private AggregateReportResponse? _report;

    [ObservableProperty]
    private IReadOnlyList<OrganisationReportRow> _rows = [];

    [ObservableProperty]
    private bool _hasDraftCancelled;

    [ObservableProperty]
    private ISeries[] _stackedSeries = [];

    [ObservableProperty]
    private Axis[] _stackedXAxes = [];

    [ObservableProperty]
    private ISeries[] _donutSeries = [];

    [ObservableProperty]
    private ISeries[] _columnSeries = [];

    [ObservableProperty]
    private Axis[] _columnXAxes = [];

    [ObservableProperty]
    private ISeries[] _lineSeries = [];

    [ObservableProperty]
    private Axis[] _lineXAxes = [];

    [ObservableProperty]
    private string _drillTitle = string.Empty;

    [ObservableProperty]
    private IReadOnlyList<DrilldownRow> _drillRows = [];

    [ObservableProperty]
    private int _drillPage = 1;

    [ObservableProperty]
    private int _drillTotalCount;

    [ObservableProperty]
    private int _drillTotalPages;

    public DashboardViewModel(ApiClient api, Func<string, string, string?>? pickSavePath = null)
    {
        _api = api;
        _pickSavePath = pickSavePath ?? PickSavePath;
        Fields =
        [
            new("All fields", null), new("Natural sciences", "NATURAL_SCIENCES"),
            new("Engineering & technology", "ENGINEERING_TECHNOLOGY"), new("Medical & health sciences", "MEDICAL_HEALTH_SCIENCES"),
            new("Agricultural sciences", "AGRICULTURAL_SCIENCES"), new("Social sciences", "SOCIAL_SCIENCES"),
            new("Humanities", "HUMANITIES"),
        ];
        _field = Fields[0];
    }

    public IReadOnlyList<StatusOption> Fields { get; }

    public IReadOnlyList<string> ExportFormats { get; } = ["JSON", "XML", "CSV", "PDF"];

    protected override IReadOnlyDictionary<string, string> ApiFields { get; } = new Dictionary<string, string>
    {
        ["from"] = nameof(FromDate),
        ["to"] = nameof(ToDate),
        ["orgId"] = nameof(Unit),
        ["callId"] = nameof(Call),
        ["researchField"] = nameof(Field),
    };

    // ---- the seven indicators as text ("N/A" when a ratio has no denominator) ----

    public string ProposalVolumeText => Report?.Kpis.ProposalVolume.ToString(CultureInfo.InvariantCulture) ?? "—";

    public string ApprovalRateText => Percent(Report?.Kpis.ApprovalRate, Report is not null);

    public string ActiveProjectsText => Report?.Kpis.ActiveProjects.ToString(CultureInfo.InvariantCulture) ?? "—";

    public string BudgetUtilisationText => Percent(Report?.Kpis.BudgetUtilisation, Report is not null);

    public string MilestoneCompletionText => Percent(Report?.Kpis.MilestoneCompletion, Report is not null);

    public string OverdueText => Report?.Kpis.OverdueMilestones.ToString(CultureInfo.InvariantCulture) ?? "—";

    /// <summary>Indicator 07: the planned and approved amounts of all categories.</summary>
    public string PlannedVsActualText => Report is null
        ? "—"
        : $"{NumberText.Money(Report.Total.Actual)} of {NumberText.Money(Report.Total.Planned)} VND";

    public bool HasOverdue => Report?.Kpis.OverdueMilestones > 0;

    public string PeriodText => Report is { Filters: var f } ? $"{f.From:yyyy-MM-dd} → {f.To:yyyy-MM-dd}" : string.Empty;

    public bool HasDrill => _drill is not null;

    public string DrillPageText => $"Page {DrillPage} of {Math.Max(DrillTotalPages, 1)} · {DrillTotalCount} records";

    private static string Percent(decimal? value, bool loaded) =>
        !loaded ? "—" : value is { } v ? v.ToString("0.##", CultureInfo.InvariantCulture) + " %" : "N/A";

    // ---- filters ----

    private string FilterQuery()
    {
        var parts = new List<string>();
        if (FromDate is { } from)
        {
            parts.Add($"from={from:yyyy-MM-dd}");
        }

        if (ToDate is { } to)
        {
            parts.Add($"to={to:yyyy-MM-dd}");
        }

        if (Unit.Value is { } unit)
        {
            parts.Add($"orgId={unit}");
        }

        if (Call.Value is { } call)
        {
            parts.Add($"callId={call}");
        }

        if (Field.Value is { } field)
        {
            parts.Add($"researchField={field}");
        }

        if (IncludeDraftCancelled)
        {
            parts.Add("includeDraftCancelled=true");
        }

        return string.Join('&', parts);
    }

    partial void OnFromDateChanged(DateTime? value) => CheckRange();

    partial void OnToDateChanged(DateTime? value) => CheckRange();

    private bool CheckRange()
    {
        var valid = FromDate is not { } from || ToDate is not { } to || from <= to;
        SetErrors(nameof(ToDate), valid ? [] : ["'To' must not be before 'From'."]);
        return valid;
    }

    // ---- loading ----

    [RelayCommand]
    public Task RefreshAsync() => RunAsync(async () =>
    {
        if (Units.Count == 1)
        {
            await LoadFilterListsAsync();
        }

        await LoadReportAsync();
    });

    /// <summary>The filter lists are read once; a failure leaves them with the "All" entry.</summary>
    private async Task LoadFilterListsAsync()
    {
        var organisations = await _api.GetOrganisationsAsync();
        Units = [AllUnits, .. organisations.Items.OrderBy(o => o.Code, StringComparer.Ordinal)
            .Select(o => new StatusOption($"{o.Code} · {o.Name}", o.OrgId.ToString(CultureInfo.InvariantCulture)))];
        var calls = await _api.GetCallsAsync();
        Calls = [AllCalls, .. calls.Items.Select(c => new StatusOption($"{c.Code} · {c.Title}", c.CallId.ToString(CultureInfo.InvariantCulture)))];
    }

    private async Task LoadReportAsync()
    {
        if (!CheckRange())
        {
            return;
        }

        var number = ++_loadNumber;
        var report = await _api.GetReportAsync(FilterQuery());
        if (number != _loadNumber)
        {
            return; // a newer request is on its way
        }

        Apply(report);
        if (_drill is not null)
        {
            await LoadDrillAsync(1);
        }
    }

    private void Apply(AggregateReportResponse report)
    {
        Report = report;
        FromDate ??= report.Filters.From.ToDateTime(TimeOnly.MinValue);
        ToDate ??= report.Filters.To.ToDateTime(TimeOnly.MinValue);
        Rows = [.. report.ByOrganisation, report.Total];
        HasDraftCancelled = report.Total.DraftCancelled is not null;
        foreach (var property in new[]
        {
            nameof(ProposalVolumeText), nameof(ApprovalRateText), nameof(ActiveProjectsText), nameof(BudgetUtilisationText),
            nameof(MilestoneCompletionText), nameof(OverdueText), nameof(PlannedVsActualText), nameof(HasOverdue), nameof(PeriodText),
        })
        {
            OnPropertyChanged(property);
        }

        BuildCharts(report);
    }

    // ---- the four charts ----

    private void BuildCharts(AggregateReportResponse report)
    {
        var units = report.ProposalsByStatus.Select(r => (r.OrgId, r.OrgCode)).Distinct().OrderBy(u => u.OrgCode, StringComparer.Ordinal).ToList();
        var stacked = new List<ISeries>();
        foreach (var status in report.ProposalsByStatus.Select(r => r.Status).Distinct().Order(StringComparer.Ordinal))
        {
            var series = new StackedColumnSeries<int>
            {
                Name = status,
                Values = [.. units.Select(u => report.ProposalsByStatus.Where(r => r.OrgId == u.OrgId && r.Status == status).Sum(r => r.Count))],
            };
            series.ChartPointPointerDown += (chart, point) =>
            {
                if (point is { Index: var i } && i >= 0 && i < units.Count)
                {
                    _ = DrillAsync(new DrillRequest($"Proposals {status} · {units[i].OrgCode}", DrilldownQuery.ProposalVolume, units[i].OrgId, Status: status));
                }
            };
            stacked.Add(series);
        }

        StackedSeries = [.. stacked];
        StackedXAxes = [new Axis { Labels = [.. units.Select(u => u.OrgCode)] }];

        DonutSeries = [.. report.DecisionOutcomes.Select(o =>
        {
            var series = new PieSeries<int> { Name = o.Outcome, Values = [o.Count], InnerRadius = 50 };
            series.ChartPointPointerDown += (chart, point) =>
                _ = DrillAsync(new DrillRequest($"Decisions {o.Outcome}", DrilldownQuery.ApprovalRate, Status: o.Outcome));
            return (ISeries)series;
        })];

        var categories = report.PlannedVsActual;
        ColumnSeries<decimal> Column(string name, Func<CategoryPlannedActual, decimal> value)
        {
            var series = new ColumnSeries<decimal> { Name = name, Values = [.. categories.Select(value)] };
            series.ChartPointPointerDown += (chart, point) =>
            {
                if (point is { Index: var i } && i >= 0 && i < categories.Count)
                {
                    _ = DrillAsync(new DrillRequest($"Approved spending · {categories[i].Category}", DrilldownQuery.PlannedVsActual, Category: categories[i].Category));
                }
            };
            return series;
        }

        ColumnSeries = [Column("Planned", c => c.Planned), Column("Actual", c => c.Actual)];
        ColumnXAxes = [new Axis { Labels = [.. categories.Select(c => c.Category)] }];

        var months = report.MonthlyExpenditure;
        var line = new LineSeries<decimal> { Name = "Actual", Values = [.. months.Select(m => m.Actual)] };
        line.ChartPointPointerDown += (chart, point) =>
        {
            if (point is { Index: var i } && i >= 0 && i < months.Count)
            {
                _ = DrillAsync(new DrillRequest($"Approved spending · {months[i].Month}", DrilldownQuery.PlannedVsActual, Month: months[i].Month));
            }
        };
        LineSeries = [line];
        LineXAxes = [new Axis { Labels = [.. months.Select(m => m.Month)] }];
    }

    // ---- drill-down ----

    /// <summary>A KPI card was clicked.</summary>
    [RelayCommand]
    private Task DrillIndicatorAsync(string metric) => DrillAsync(metric switch
    {
        DrilldownQuery.ProposalVolume => new DrillRequest("Submitted proposals", metric),
        DrilldownQuery.ApprovalRate => new DrillRequest("Decisions", metric),
        DrilldownQuery.ActiveProjects => new DrillRequest("Active projects", metric),
        DrilldownQuery.BudgetUtilisation => new DrillRequest("Approved spending", metric),
        DrilldownQuery.MilestoneCompletion => new DrillRequest("Due milestones", metric),
        DrilldownQuery.OverdueMilestones => new DrillRequest("Overdue milestones", metric),
        _ => new DrillRequest("Approved spending", DrilldownQuery.PlannedVsActual),
    });

    /// <summary>A cell of the summary table was clicked: the column picks the indicator, the row the unit.</summary>
    public Task DrillTableCellAsync(OrganisationReportRow row, string column)
    {
        var unit = row.OrgId == 0 ? null : (int?)row.OrgId;
        var label = row.OrgId == 0 ? "all units" : row.OrgCode;
        return column switch
        {
            "Submitted" => DrillAsync(new($"Proposals · {label}", DrilldownQuery.ProposalVolume, unit)),
            "Approved" => DrillAsync(new($"Approved decisions · {label}", DrilldownQuery.ApprovalRate, unit, Status: "APPROVED")),
            "Rejected" => DrillAsync(new($"Rejected decisions · {label}", DrilldownQuery.ApprovalRate, unit, Status: "REJECTED")),
            "Approval %" => DrillAsync(new($"Decisions · {label}", DrilldownQuery.ApprovalRate, unit)),
            "Active projects" => DrillAsync(new($"Active projects · {label}", DrilldownQuery.ActiveProjects, unit)),
            "Planned" or "Actual" or "Utilisation %" =>
                DrillAsync(new($"Approved spending · {label}", DrilldownQuery.BudgetUtilisation, unit)),
            "Overdue" => DrillAsync(new($"Overdue milestones · {label}", DrilldownQuery.OverdueMilestones, unit)),
            _ => Task.CompletedTask,
        };
    }

    public Task DrillAsync(DrillRequest request)
    {
        _drill = request;
        DrillTitle = request.Title;
        OnPropertyChanged(nameof(HasDrill));
        return RunAsync(() => LoadDrillAsync(1));
    }

    private async Task LoadDrillAsync(int page)
    {
        if (_drill is not { } drill)
        {
            return;
        }

        var number = ++_drillNumber;
        var query = FilterQuery();
        if (drill.OrgId is { } org)
        {
            // the clicked row's unit replaces the unit filter
            query = string.Join('&', query.Split('&', StringSplitOptions.RemoveEmptyEntries).Where(p => !p.StartsWith("orgId=", StringComparison.Ordinal)));
            query += $"&orgId={org}";
        }

        query += $"&metric={drill.Metric}&page={page}&pageSize={DrillPageSize}";
        if (drill.Category is { } category)
        {
            query += $"&category={category}";
        }

        if (drill.Month is { } month)
        {
            query += $"&month={month}";
        }

        if (drill.Status is { } status)
        {
            query += $"&status={status}";
        }

        var result = await _api.GetDrilldownAsync(query.TrimStart('&'));
        if (number != _drillNumber)
        {
            return;
        }

        DrillRows = result.Items;
        DrillPage = result.Page;
        DrillTotalCount = result.TotalCount;
        DrillTotalPages = result.TotalPages;
        OnPropertyChanged(nameof(DrillPageText));
    }

    [RelayCommand]
    private Task DrillPreviousAsync() => DrillPage > 1 ? RunAsync(() => LoadDrillAsync(DrillPage - 1)) : Task.CompletedTask;

    [RelayCommand]
    private Task DrillNextAsync() => DrillPage < DrillTotalPages ? RunAsync(() => LoadDrillAsync(DrillPage + 1)) : Task.CompletedTask;

    [RelayCommand]
    private void CloseDrill()
    {
        _drill = null;
        DrillRows = [];
        DrillTitle = string.Empty;
        OnPropertyChanged(nameof(HasDrill));
    }

    // ---- export ----

    [RelayCommand]
    private Task ExportAsync(string format) => RunAsync(async () =>
    {
        if (!CheckRange())
        {
            return;
        }

        var extension = format.ToLowerInvariant();
        var (content, name) = await _api.ExportReportAsync(FilterQuery(), extension);
        if (_pickSavePath(name, extension) is not { } path)
        {
            Show("Export cancelled.");
            return;
        }

        await File.WriteAllBytesAsync(path, content);
        Show($"Saved {Path.GetFileName(path)} ({content.Length / 1024 + 1} KB).");
    });

    private static string? PickSavePath(string suggestedName, string extension)
    {
        var dialog = new Microsoft.Win32.SaveFileDialog
        {
            FileName = suggestedName,
            DefaultExt = "." + extension,
            Filter = $"{extension.ToUpperInvariant()} file (*.{extension})|*.{extension}",
        };
        return dialog.ShowDialog() == true ? dialog.FileName : null;
    }
}
