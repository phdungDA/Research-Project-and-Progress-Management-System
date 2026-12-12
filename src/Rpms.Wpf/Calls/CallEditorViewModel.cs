using System.Collections.ObjectModel;
using System.Collections.Specialized;
using System.ComponentModel;
using System.Net.Http;
using System.Text.RegularExpressions;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Rpms.Contracts.Calls;
using Rpms.Contracts.Common;
using Rpms.Contracts.History;
using Rpms.Contracts.Researchers;
using Rpms.Wpf.Api;
using Rpms.Wpf.Common;
using Rpms.Wpf.Proposals;

namespace Rpms.Wpf.Calls;

/// <summary>
/// One call: its information, criteria, committee and status history (SCR-02). The Research Office edits; every other role reads.
/// What can be edited follows the status (SRS 2.2): everything while DRAFT, the committee also while PUBLISHED.
/// </summary>
public partial class CallEditorViewModel : ValidatableViewModel
{
    public const int MaxCriteria = 20;

    private readonly ApiClient _api;
    private readonly bool _isOffice;
    private readonly Func<string, bool> _confirm;
    private readonly Func<int?, Task> _changed;
    private bool _filling;

    [ObservableProperty]
    private string _code = string.Empty;

    [ObservableProperty]
    private string _title = string.Empty;

    [ObservableProperty]
    private string _fiscalYear = string.Empty;

    [ObservableProperty]
    private DateTime? _openDate;

    [ObservableProperty]
    private DateTime? _closeDate;

    [ObservableProperty]
    private string _maxBudget = string.Empty;

    [ObservableProperty]
    private CriterionRow? _selectedCriterion;

    [ObservableProperty]
    private string _candidateSearch = string.Empty;

    [ObservableProperty]
    private IReadOnlyList<CommitteeEntry> _candidates = [];

    [ObservableProperty]
    private CommitteeEntry? _selectedCandidate;

    [ObservableProperty]
    private CommitteeEntry? _selectedMember;

    [ObservableProperty]
    private IReadOnlyList<HistoryRow> _history = [];

    [ObservableProperty]
    private string? _message;

    [ObservableProperty]
    private bool _isError;

    /// <param name="changed">Called after a successful write with the call to keep selected, or null after a delete.</param>
    public CallEditorViewModel(
        ApiClient api, bool isOffice, CallDetailResponse? call, Func<string, bool> confirm, Func<int?, Task> changed)
    {
        (_api, _isOffice, _confirm, _changed) = (api, isOffice, confirm, changed);
        Criteria.CollectionChanged += OnCriteriaChanged;
        Fill(call);
    }

    public int? CallId { get; private set; }

    /// <summary>DRAFT, PUBLISHED or CLOSED; DRAFT for a call that is not saved yet.</summary>
    public string Status { get; private set; } = "DRAFT";

    public ObservableCollection<CriterionRow> Criteria { get; } = [];

    public ObservableCollection<CommitteeEntry> Committee { get; } = [];

    public bool InfoDirty { get; private set; }

    public bool CriteriaDirty { get; private set; }

    public bool CommitteeDirty { get; private set; }

    public bool IsDirty => InfoDirty || CriteriaDirty || CommitteeDirty;

    public string Heading => CallId is null ? "New call" : $"{Code} · {Status}";

    public bool CanEditDraft => _isOffice && Status == "DRAFT";

    public bool IsReadOnly => !CanEditDraft;

    public bool CanEditCriteria => CanEditDraft && CallId is not null;

    public bool CriteriaReadOnly => !CanEditCriteria;

    public bool CanEditCommittee => _isOffice && CallId is not null && Status != "CLOSED";

    public bool CanPublish => CanEditDraft && CallId is not null;

    public bool CanDelete => CanPublish;

    public bool CanClose => _isOffice && Status == "PUBLISHED";

    /// <summary>The live weight total; lines that are not numbers yet count as 0 (BR-06).</summary>
    public decimal WeightTotal => Criteria.Sum(c => NumberText.TryParseDecimal(c.Weight, out var w) ? w : 0m);

    public bool IsWeightComplete => WeightTotal == 100m;

    public string WeightTotalText => $"Weight total: {NumberText.Number(WeightTotal)}%"
        + (IsWeightComplete ? string.Empty : " (must be 100% to publish)");

    partial void OnCodeChanged(string value) => InfoEdited(nameof(Code));

    partial void OnTitleChanged(string value) => InfoEdited(nameof(Title));

    partial void OnFiscalYearChanged(string value) => InfoEdited(nameof(FiscalYear));

    partial void OnOpenDateChanged(DateTime? value) => InfoEdited(nameof(OpenDate));

    partial void OnCloseDateChanged(DateTime? value) => InfoEdited(nameof(CloseDate));

    partial void OnMaxBudgetChanged(string value) => InfoEdited(nameof(MaxBudget));

    [RelayCommand]
    private Task SaveInfoAsync() => RunAsync(async () =>
    {
        if (ValidateInfo() is not { } request)
        {
            return;
        }

        var wasNew = CallId is null;
        var saved = CallId is { } id
            ? await _api.PutAsync<CallDetailResponse>($"calls/{id}", request)
            : await _api.PostAsync<CallDetailResponse>("calls", request);
        Fill(saved, keepCriteria: CriteriaDirty, keepCommittee: CommitteeDirty);
        InfoDirty = false;
        await _changed(saved.CallId);
        if (wasNew)
        {
            await LoadHistoryAsync();
        }

        Show(wasNew ? "Call created. Now add its criteria and committee." : "Call saved.");
    });

    [RelayCommand]
    private void AddCriterion()
    {
        if (Criteria.Count >= MaxCriteria)
        {
            Show($"A call can have at most {MaxCriteria} criteria.", isError: true);
            return;
        }

        Criteria.Add(new CriterionRow { MaxScore = "10" });
    }

    [RelayCommand]
    private void RemoveCriterion()
    {
        if (SelectedCriterion is { } row)
        {
            Criteria.Remove(row);
        }
    }

    [RelayCommand]
    private Task SaveCriteriaAsync() => RunAsync(async () =>
    {
        if (CallId is not { } id || ValidateCriteria() is not { } request)
        {
            return;
        }

        var saved = await _api.PutAsync<CallDetailResponse>($"calls/{id}/criteria", request);
        Fill(saved, keepInfo: InfoDirty, keepCommittee: CommitteeDirty);
        CriteriaDirty = false;
        await _changed(id);
        Show("Criteria saved.");
    });

    /// <summary>Researchers whose account holds ROLE_COM, the only accounts the API accepts on a committee.</summary>
    [RelayCommand]
    private Task FindCandidatesAsync() => RunAsync(async () =>
    {
        var query = "researchers?pageSize=100&role=ROLE_COM";
        if (!string.IsNullOrWhiteSpace(CandidateSearch))
        {
            query += $"&search={Uri.EscapeDataString(CandidateSearch.Trim())}";
        }

        var found = await _api.GetAsync<PagedResult<ResearcherResponse>>(query);
        Candidates = found.Items
            .Where(r => r.UserId is { } userId && Committee.All(m => m.UserId != userId))
            .Select(r => new CommitteeEntry(r.UserId!.Value, r.FullName, r.Email))
            .ToList();
        if (Candidates.Count == 0)
        {
            Show("No researcher with a committee account (ROLE_COM) matches.", isError: true);
        }
    });

    [RelayCommand]
    private void AddMember()
    {
        if (SelectedCandidate is not { } person || !CanEditCommittee)
        {
            return;
        }

        Committee.Add(person);
        Candidates = Candidates.Where(c => c.UserId != person.UserId).ToList();
        CommitteeDirty = true;
    }

    [RelayCommand]
    private void RemoveMember()
    {
        if (SelectedMember is { } member && CanEditCommittee)
        {
            Committee.Remove(member);
            CommitteeDirty = true;
        }
    }

    [RelayCommand]
    private Task SaveCommitteeAsync() => RunAsync(async () =>
    {
        if (CallId is not { } id)
        {
            return;
        }

        var saved = await _api.PutAsync<CallDetailResponse>(
            $"calls/{id}/committee", new ReplaceCommitteeRequest(Committee.Select(m => m.UserId).ToList()));
        Fill(saved, keepInfo: InfoDirty, keepCriteria: CriteriaDirty);
        CommitteeDirty = false;
        await _changed(id);
        Show("Committee saved.");
    });

    [RelayCommand]
    private Task PublishAsync() => RunAsync(async () =>
    {
        if (CallId is not { } id)
        {
            return;
        }

        // The API publishes what is stored, not what is on screen.
        if (IsDirty)
        {
            Show("Save your changes before publishing.", isError: true);
            return;
        }

        if (!_confirm($"Publish {Code}? Its information and criteria can no longer be changed."))
        {
            return;
        }

        Fill(await _api.PatchAsync<CallDetailResponse>($"calls/{id}/publish"));
        await _changed(id);
        await LoadHistoryAsync();
        Show("Call published.");
    });

    [RelayCommand]
    private Task CloseCallAsync() => RunAsync(async () =>
    {
        if (CallId is not { } id || !_confirm($"Close {Code}? No new proposal can be submitted to it."))
        {
            return;
        }

        Fill(await _api.PatchAsync<CallDetailResponse>($"calls/{id}/close"));
        await _changed(id);
        await LoadHistoryAsync();
        Show("Call closed.");
    });

    [RelayCommand]
    private Task DeleteAsync() => RunAsync(async () =>
    {
        if (CallId is not { } id || !_confirm($"Delete the draft call {Code}? This cannot be undone."))
        {
            return;
        }

        await _api.SendAsync(HttpMethod.Delete, $"calls/{id}");
        InfoDirty = CriteriaDirty = CommitteeDirty = false;
        await _changed(null);
    });

    /// <summary>
    /// Loads the status changes of the stored call, newest first (SRS 6.1: every detail screen shows its history).
    /// Every role that may read the call may read its history.
    /// </summary>
    public async Task LoadHistoryAsync()
    {
        if (CallId is not { } id)
        {
            History = [];
            return;
        }

        try
        {
            var page = await _api.GetAsync<PagedResult<HistoryEntryResponse>>(
                $"history?entityType=CALL&entityId={id}&pageSize=100&sortDir=desc");
            History = page.Items.Select(h => new HistoryRow(
                h.ChangedAt.ToLocalTime(),
                h.FromStatus is null ? h.ToStatus : $"{h.FromStatus} → {h.ToStatus}",
                h.ChangedByName ?? (h.ChangedBy is { } user ? $"Account {user}" : "—"),
                h.Note)).ToList();
        }
        catch (ApiException ex)
        {
            Show(ex.Message, isError: true);
        }
    }

    /// <summary>Shows a stored call (or an empty form); parts with unsaved edits can be kept.</summary>
    private void Fill(
        CallDetailResponse? call, bool keepInfo = false, bool keepCriteria = false, bool keepCommittee = false)
    {
        _filling = true;
        CallId = call?.CallId;
        Status = call?.Status ?? "DRAFT";
        if (!keepInfo)
        {
            Code = call?.Code ?? string.Empty;
            Title = call?.Title ?? string.Empty;
            FiscalYear = (call?.FiscalYear ?? DateTime.Today.Year).ToString();
            OpenDate = call?.OpenDate.ToDateTime(TimeOnly.MinValue);
            CloseDate = call?.CloseDate.ToDateTime(TimeOnly.MinValue);
            MaxBudget = call is null ? string.Empty : NumberText.Money(call.MaxBudget);
        }

        if (!keepCriteria)
        {
            foreach (var row in Criteria)
            {
                row.PropertyChanged -= OnCriterionEdited;
            }

            Criteria.Clear();
            foreach (var c in call?.Criteria ?? [])
            {
                Criteria.Add(new CriterionRow
                {
                    Name = c.Name,
                    Description = c.Description ?? string.Empty,
                    Weight = NumberText.Number(c.WeightPercent),
                    MaxScore = NumberText.Number(c.MaxScore),
                });
            }
        }

        if (!keepCommittee)
        {
            Committee.Clear();
            foreach (var m in call?.Committee ?? [])
            {
                Committee.Add(new CommitteeEntry(m.UserId, m.FullName ?? m.Email ?? $"Account {m.UserId}", m.Email));
            }
        }

        _filling = false;

        // An empty string refreshes every binding: status-dependent flags, heading and totals.
        OnPropertyChanged(string.Empty);
    }

    private void InfoEdited(string property)
    {
        SetErrors(property);
        if (!_filling)
        {
            InfoDirty = true;
        }
    }

    private void OnCriteriaChanged(object? sender, NotifyCollectionChangedEventArgs e)
    {
        foreach (var row in e.NewItems?.OfType<CriterionRow>() ?? [])
        {
            row.PropertyChanged += OnCriterionEdited;
        }

        CriteriaEdited();
    }

    private void OnCriterionEdited(object? sender, PropertyChangedEventArgs e) => CriteriaEdited();

    private void CriteriaEdited()
    {
        if (!_filling)
        {
            CriteriaDirty = true;
        }

        OnPropertyChanged(nameof(WeightTotal));
        OnPropertyChanged(nameof(WeightTotalText));
        OnPropertyChanged(nameof(IsWeightComplete));
    }

    /// <summary>Same checks as CallRequestValidator, plus BR-04 (1); null when something is wrong.</summary>
    private CallRequest? ValidateInfo()
    {
        var code = Code.Trim();
        SetErrors(nameof(Code), CodePattern().IsMatch(code)
            ? []
            : ["2 to 50 upper-case letters, digits, '-' or '_'."]);
        SetErrors(nameof(Title), Title.Trim() switch
        {
            "" => ["Enter a title."],
            { Length: > 300 } => ["The title is too long."],
            _ => [],
        });
        var yearOk = int.TryParse(FiscalYear.Trim(), out var year) && year is >= 2000 and <= 2100;
        SetErrors(nameof(FiscalYear), yearOk ? [] : ["Enter a year from 2000 to 2100."]);
        SetErrors(nameof(OpenDate), OpenDate is null ? ["Choose the opening date."] : []);
        SetErrors(nameof(CloseDate), CloseDate switch
        {
            null => ["Choose the closing date."],
            { } close when OpenDate is { } open && close <= open => ["Must be after the opening date."],
            _ => [],
        });
        var budgetOk = NumberText.TryParseMoney(MaxBudget, out var budget) && budget > 0;
        SetErrors(nameof(MaxBudget), budgetOk ? [] : ["Enter an amount above 0 in whole VND."]);

        string[] fields = [nameof(Code), nameof(Title), nameof(FiscalYear), nameof(OpenDate), nameof(CloseDate), nameof(MaxBudget)];
        return fields.Any(f => GetErrors(f).Cast<string>().Any())
            ? null
            : new CallRequest(code, Title.Trim(), year,
                DateOnly.FromDateTime(OpenDate!.Value), DateOnly.FromDateTime(CloseDate!.Value), budget);
    }

    private ReplaceCriteriaRequest? ValidateCriteria()
    {
        var items = new List<CriterionRequest>();
        foreach (var (row, number) in Criteria.Select((row, i) => (row, i + 1)))
        {
            var weightOk = NumberText.TryParseDecimal(row.Weight, out var weight) && weight is > 0 and <= 100;
            var scoreOk = NumberText.TryParseDecimal(row.MaxScore, out var score) && score is > 0 and <= 100;
            if (row.Name.Trim() is "" or { Length: > 200 } || row.Description.Length > 1000 || !weightOk || !scoreOk)
            {
                Show($"Criterion {number}: it needs a name, and a weight and maximum score from 0.01 to 100.", isError: true);
                return null;
            }

            items.Add(new CriterionRequest(row.Name.Trim(), row.Description.Trim(), weight, score));
        }

        return new ReplaceCriteriaRequest(items);
    }

    private async Task RunAsync(Func<Task> work)
    {
        Message = null;
        try
        {
            await work();
        }
        catch (ApiException ex)
        {
            var onForm = false;
            foreach (var (field, property) in new[]
                     {
                         ("code", nameof(Code)), ("title", nameof(Title)), ("fiscalYear", nameof(FiscalYear)),
                         ("openDate", nameof(OpenDate)), ("closeDate", nameof(CloseDate)), ("maxBudget", nameof(MaxBudget)),
                     })
            {
                if (ex.FieldErrors.TryGetValue(field, out var messages))
                {
                    SetErrors(property, messages);
                    onForm = true;
                }
            }

            // Shown below the tabs too, because the field may be on another tab.
            Show(onForm ? "Check the marked fields." : ex.Message, isError: true);
        }
    }

    private void Show(string message, bool isError = false) => (Message, IsError) = (message, isError);

    [GeneratedRegex(@"^[A-Z0-9][A-Z0-9\-_]{1,49}$")]
    private static partial Regex CodePattern();
}
