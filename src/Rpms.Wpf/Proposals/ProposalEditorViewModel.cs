using System.Collections.ObjectModel;
using System.Collections.Specialized;
using System.ComponentModel;
using System.IO;
using System.Net.Http;
using System.Text.RegularExpressions;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Rpms.Contracts.Auth;
using Rpms.Contracts.Calls;
using Rpms.Contracts.Common;
using Rpms.Contracts.History;
using Rpms.Contracts.Proposals;
using Rpms.Contracts.Researchers;
using Rpms.Wpf.Api;
using Rpms.Wpf.Auth;
using Rpms.Wpf.Calls;
using Rpms.Wpf.Common;

namespace Rpms.Wpf.Proposals;

/// <summary>
/// One proposal (SCR-03): content, budget, milestone plan, members and status history. The buttons follow the status
/// and the caller's place in the proposal; the API checks every action again.
/// </summary>
public partial class ProposalEditorViewModel : ValidatableViewModel
{
    private readonly ApiClient _api;
    private readonly CurrentUserResponse _user;
    private readonly Func<string, bool> _confirm;
    private readonly Func<int?, Task> _changed;
    private readonly Func<string, string?> _pickSavePath;
    private ProposalDetailResponse? _stored;
    private int? _piResearcherId;
    private bool _filling;

    [ObservableProperty]
    private CallSummaryResponse? _selectedCall;

    [ObservableProperty]
    private string _title = string.Empty;

    [ObservableProperty]
    private StatusOption? _field;

    [ObservableProperty]
    private string _duration = string.Empty;

    [ObservableProperty]
    private string _keywords = string.Empty;

    [ObservableProperty]
    private BudgetRow? _selectedBudget;

    [ObservableProperty]
    private MilestoneRow? _selectedMilestone;

    [ObservableProperty]
    private string _peopleSearch = string.Empty;

    [ObservableProperty]
    private IReadOnlyList<ResearcherResponse> _people = [];

    [ObservableProperty]
    private ResearcherResponse? _selectedPerson;

    [ObservableProperty]
    private ProposalMemberResponse? _selectedMember;

    [ObservableProperty]
    private string _piName = string.Empty;

    [ObservableProperty]
    private IReadOnlyList<HistoryRow> _history = [];

    [ObservableProperty]
    private string? _budgetError;

    [ObservableProperty]
    private string? _milestoneError;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(BudgetTotalText))]
    private decimal? _maxBudget;

    [ObservableProperty]
    private string? _message;

    [ObservableProperty]
    private bool _isError;

    public ProposalEditorViewModel(
        ApiClient api,
        CurrentUserResponse user,
        ProposalDetailResponse? proposal,
        IReadOnlyList<CallSummaryResponse> openCalls,
        Func<string, bool> confirm,
        Func<int?, Task> changed,
        Func<string, string?> pickSavePath)
    {
        (_api, _user, _confirm, _changed, _pickSavePath) = (api, user, confirm, changed, pickSavePath);
        OpenCalls = openCalls;
        Budget.CollectionChanged += OnRowsChanged;
        Milestones.CollectionChanged += OnRowsChanged;
        Fill(proposal);
    }

    /// <summary>PUBLISHED calls, for a new proposal.</summary>
    public IReadOnlyList<CallSummaryResponse> OpenCalls { get; }

    public IReadOnlyList<StatusOption> Fields => ResearchFields.All;

    public ObservableCollection<BudgetRow> Budget { get; } = [];

    public ObservableCollection<MilestoneRow> Milestones { get; } = [];

    public ObservableCollection<ProposalMemberResponse> Members { get; } = [];

    public int? ProposalId => _stored?.ProposalId;

    public string Status => _stored?.Status ?? "DRAFT";

    public bool ContentDirty { get; private set; }

    public bool MembersDirty { get; private set; }

    public bool IsDirty => ContentDirty || MembersDirty;

    public bool IsNew => _stored is null;

    public bool IsExisting => !IsNew;

    public string Heading => IsNew ? "New proposal" : $"Proposal {ProposalId} · {Status} · round {_stored!.RoundNo}";

    public string CallText => _stored is null ? string.Empty : $"{_stored.CallCode}: {_stored.CallTitle}";

    private bool IsAuthorRole => Has(RoleNames.Researcher) || Has(RoleNames.PrincipalInvestigator);

    private bool IsMember => _user.ResearcherId is { } me && _stored?.Members.Any(m => m.ResearcherId == me) == true;

    private bool IsPi => Has(RoleNames.PrincipalInvestigator) && _user.ResearcherId is { } me
        && _stored?.Members.Any(m => m.IsPi && m.ResearcherId == me) == true;

    private bool IsOpen => Status is "DRAFT" or "REVISION_REQUIRED";

    public bool CanEdit => IsNew ? IsAuthorRole : IsOpen && IsAuthorRole && IsMember;

    public bool IsReadOnly => !CanEdit;

    /// <summary>A creator without ROLE_PI has to name the PI (SRS 2.3).</summary>
    public bool NeedsPi => IsNew && !Has(RoleNames.PrincipalInvestigator);

    public bool CanManageMembers => IsPi && IsOpen;

    public bool CanSearchPeople => CanManageMembers || NeedsPi;

    public bool CanSubmit => IsPi && IsOpen;

    public bool CanWithdraw => IsPi && Status is "DRAFT" or "SUBMITTED" or "REVISION_REQUIRED";

    public bool CanDelete => IsPi && Status == "DRAFT";

    public bool CanExport => !IsNew && (IsAuthorRole || Has(RoleNames.ResearchOffice));

    public string BudgetTotalText
    {
        get
        {
            var total = Budget.Sum(r => NumberText.TryParseMoney(r.Amount, out var amount) ? amount : 0m);
            var maximum = MaxBudget is { } max ? $" of at most {NumberText.Money(max)}" : string.Empty;
            var over = total > MaxBudget ? " (over the call maximum)" : string.Empty;
            return $"Requested budget: {NumberText.Money(total)} VND{maximum}{over}";
        }
    }

    partial void OnSelectedCallChanged(CallSummaryResponse? value)
    {
        if (IsNew)
        {
            MaxBudget = value?.MaxBudget;
        }

        Edited(nameof(SelectedCall));
    }

    partial void OnTitleChanged(string value) => Edited(nameof(Title));

    partial void OnFieldChanged(StatusOption? value) => Edited(nameof(Field));

    partial void OnDurationChanged(string value) => Edited(nameof(Duration));

    partial void OnKeywordsChanged(string value) => Edited(nameof(Keywords));

    public void ShowImported() => Show("Draft imported from XML.");

    /// <summary>Loads what is not part of the proposal itself: the history and the call's maximum budget.</summary>
    public async Task LoadExtrasAsync()
    {
        if (_stored is not { } proposal)
        {
            return;
        }

        try
        {
            var page = await _api.GetAsync<PagedResult<HistoryEntryResponse>>(
                $"history?entityType=PROPOSAL&entityId={proposal.ProposalId}&pageSize=100&sortDir=desc");
            History = page.Items.Select(h => new HistoryRow(
                h.ChangedAt.ToLocalTime(),
                h.FromStatus is null ? h.ToStatus : $"{h.FromStatus} → {h.ToStatus}",
                h.ChangedByName ?? (h.ChangedBy is { } id ? $"Account {id}" : "—"),
                h.Note)).ToList();

            // Reviewers may not read calls (SRS 4.4); the maximum is then left out.
            if (IsAuthorRole || Has(RoleNames.ResearchOffice))
            {
                MaxBudget = (await _api.GetAsync<CallDetailResponse>($"calls/{proposal.CallId}")).MaxBudget;
            }
        }
        catch (ApiException ex)
        {
            Show(ex.Message, isError: true);
        }
    }

    [RelayCommand]
    private void AddBudgetLine()
    {
        var unused = BudgetRow.Categories.FirstOrDefault(c => Budget.All(r => r.Category != c));
        if (unused is not null)
        {
            Budget.Add(new BudgetRow { Category = unused });
        }
    }

    [RelayCommand]
    private void RemoveBudgetLine()
    {
        if (SelectedBudget is { } row)
        {
            Budget.Remove(row);
        }
    }

    [RelayCommand]
    private void AddMilestone()
    {
        var number = 1;
        while (Milestones.Any(m => m.Code == $"M{number}"))
        {
            number++;
        }

        Milestones.Add(new MilestoneRow { Code = $"M{number}" });
    }

    [RelayCommand]
    private void RemoveMilestone()
    {
        if (SelectedMilestone is { } row)
        {
            Milestones.Remove(row);
        }
    }

    [RelayCommand]
    private Task SaveAsync() => RunAsync(async () =>
    {
        if (Validate() is not { } content)
        {
            Show("Check the marked fields on the General, Budget and Milestones tabs.", isError: true);
            return;
        }

        var wasNew = IsNew;
        var saved = _stored is { } stored
            ? await _api.PutAsync<ProposalDetailResponse>($"proposals/{stored.ProposalId}", new UpdateProposalRequest(
                content.Title, content.ResearchField, content.DurationMonths, content.BudgetItems, content.Keywords,
                content.Milestones, stored.RowVersion))
            : await _api.PostAsync<ProposalDetailResponse>("proposals", content);
        await ShowStoredAsync(saved, keepMembers: MembersDirty);
        Show(wasNew ? "Draft created." : "Proposal saved.");
    });

    [RelayCommand]
    private Task FindPeopleAsync() => RunAsync(async () =>
    {
        var query = "researchers?pageSize=100";
        if (!string.IsNullOrWhiteSpace(PeopleSearch))
        {
            query += $"&search={Uri.EscapeDataString(PeopleSearch.Trim())}";
        }

        var found = await _api.GetAsync<PagedResult<ResearcherResponse>>(query);
        People = found.Items.Where(r => Members.All(m => m.ResearcherId != r.ResearcherId)).ToList();
        if (People.Count == 0)
        {
            Show("No researcher matches.", isError: true);
        }
    });

    [RelayCommand]
    private void ChoosePi()
    {
        if (NeedsPi && SelectedPerson is { } person)
        {
            _piResearcherId = person.ResearcherId;
            PiName = $"{person.FullName} ({person.Email})";
            Edited(nameof(PiName));
        }
    }

    [RelayCommand]
    private void AddMember()
    {
        if (!CanManageMembers || SelectedPerson is not { } person)
        {
            return;
        }

        Members.Add(new ProposalMemberResponse(person.ResearcherId, person.FullName, person.Email, person.OrgCode, false));
        People = People.Where(p => p.ResearcherId != person.ResearcherId).ToList();
        MembersDirty = true;
    }

    [RelayCommand]
    private void RemoveMember()
    {
        if (!CanManageMembers || SelectedMember is not { } member)
        {
            return;
        }

        if (member.IsPi)
        {
            Show("The PI cannot be removed.", isError: true);
            return;
        }

        Members.Remove(member);
        MembersDirty = true;
    }

    [RelayCommand]
    private Task SaveMembersAsync() => RunAsync(async () =>
    {
        // A new member list changes the row version, so unsaved content could no longer be saved.
        if (ProposalId is not { } id || Blocked(ContentDirty, "Save the proposal before the members."))
        {
            return;
        }

        var request = new ReplaceMembersRequest(
            Members.Select(m => new ProposalMemberRequest(m.ResearcherId, m.IsPi)).ToList());
        await ShowStoredAsync(await _api.PutAsync<ProposalDetailResponse>($"proposals/{id}/members", request));
        Show("Members saved.");
    });

    [RelayCommand]
    private Task SubmitAsync() => RunAsync(async () =>
    {
        // The API submits what is stored, not what is on screen.
        if (ProposalId is not { } id || Blocked(IsDirty, "Save your changes before submitting.")
            || !_confirm("Submit this proposal? It cannot be changed while it is under review."))
        {
            return;
        }

        await ShowStoredAsync(await _api.PostAsync<ProposalDetailResponse>($"proposals/{id}/submit"));
        Show("Proposal submitted.");
    });

    [RelayCommand]
    private Task WithdrawAsync() => RunAsync(async () =>
    {
        if (ProposalId is not { } id || !_confirm("Withdraw this proposal? It cannot be submitted again."))
        {
            return;
        }

        await ShowStoredAsync(await _api.PostAsync<ProposalDetailResponse>($"proposals/{id}/cancel"));
        Show("Proposal withdrawn.");
    });

    [RelayCommand]
    private Task DeleteAsync() => RunAsync(async () =>
    {
        if (ProposalId is not { } id || !_confirm("Delete this draft? This cannot be undone."))
        {
            return;
        }

        await _api.SendAsync(HttpMethod.Delete, $"proposals/{id}");
        ContentDirty = MembersDirty = false;
        await _changed(null);
    });

    [RelayCommand]
    private Task ExportAsync() => RunAsync(async () =>
    {
        if (ProposalId is not { } id || _pickSavePath($"proposal-{id}.xml") is not { } path)
        {
            return;
        }

        using var request = new HttpRequestMessage(HttpMethod.Get, $"proposals/{id}/export-xml");
        using var response = await _api.SendAsync(request);
        await File.WriteAllBytesAsync(path, await response.Content.ReadAsByteArrayAsync());
        Show($"Saved to {path}.");
    });

    /// <summary>Drops the unsaved changes and reads the proposal again, for example after a write conflict.</summary>
    [RelayCommand]
    private Task ReloadAsync() => RunAsync(async () =>
    {
        if (ProposalId is { } id && (!IsDirty || _confirm("Discard the changes you have not saved?")))
        {
            await ShowStoredAsync(await _api.GetAsync<ProposalDetailResponse>($"proposals/{id}"));
        }
    });

    private async Task ShowStoredAsync(ProposalDetailResponse proposal, bool keepMembers = false)
    {
        Fill(proposal, keepMembers);
        await LoadExtrasAsync();
        await _changed(proposal.ProposalId);
    }

    private void Fill(ProposalDetailResponse? proposal, bool keepMembers = false)
    {
        _filling = true;
        _stored = proposal;
        Title = proposal?.Title ?? string.Empty;
        Field = ResearchFields.All.FirstOrDefault(f => f.Value == proposal?.ResearchField);
        Duration = proposal?.DurationMonths.ToString() ?? "12";
        Keywords = string.Join(Environment.NewLine, proposal?.Keywords ?? []);

        foreach (var row in Budget.Cast<INotifyPropertyChanged>().Concat(Milestones))
        {
            row.PropertyChanged -= OnRowEdited;
        }

        Budget.Clear();
        foreach (var item in proposal?.BudgetItems ?? [])
        {
            Budget.Add(new BudgetRow { Category = item.Category, Amount = NumberText.Money(item.Amount) });
        }

        Milestones.Clear();
        foreach (var m in proposal?.Milestones ?? [])
        {
            Milestones.Add(new MilestoneRow { Code = m.Code, Title = m.Title, TargetMonth = m.TargetMonth.ToString() });
        }

        if (!keepMembers)
        {
            Members.Clear();
            foreach (var member in proposal?.Members ?? [])
            {
                Members.Add(member);
            }

            MembersDirty = false;
        }

        BudgetError = MilestoneError = null;
        ContentDirty = false;
        _filling = false;

        // An empty string refreshes every binding: status-dependent flags, heading and totals.
        OnPropertyChanged(string.Empty);
    }

    private void Edited(string property)
    {
        SetErrors(property);
        if (!_filling)
        {
            ContentDirty = true;
        }
    }

    private void OnRowsChanged(object? sender, NotifyCollectionChangedEventArgs e)
    {
        foreach (var row in e.NewItems?.OfType<INotifyPropertyChanged>() ?? [])
        {
            row.PropertyChanged += OnRowEdited;
        }

        RowsEdited();
    }

    private void OnRowEdited(object? sender, PropertyChangedEventArgs e) => RowsEdited();

    private void RowsEdited()
    {
        if (!_filling)
        {
            ContentDirty = true;
        }

        OnPropertyChanged(nameof(BudgetTotalText));
    }

    /// <summary>Same checks as the validators of the API (they mirror the XSD); null when something is wrong.</summary>
    private CreateProposalRequest? Validate()
    {
        var title = Title.Trim();
        var durationOk = int.TryParse(Duration.Trim(), out var duration) && duration is >= 3 and <= 60;
        var keywords = Keywords.Split(['\r', '\n', ','], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);

        SetErrors(nameof(SelectedCall), IsNew && SelectedCall is null ? ["Choose a published call."] : []);
        SetErrors(nameof(Title), title.Length is < 10 or > 300 ? ["The title needs 10 to 300 characters."] : []);
        SetErrors(nameof(Field), Field is null ? ["Choose a research field."] : []);
        SetErrors(nameof(Duration), durationOk ? [] : ["3 to 60 months."]);
        SetErrors(nameof(Keywords),
            keywords.Length is < 3 or > 10 || keywords.Any(k => k.Length is < 2 or > 50)
            || keywords.Distinct(StringComparer.OrdinalIgnoreCase).Count() != keywords.Length
                ? ["3 to 10 different keywords of 2 to 50 characters, one per line."]
                : []);
        SetErrors(nameof(PiName), NeedsPi && _piResearcherId is null ? ["Find and choose the PI."] : []);

        var items = new List<ProposalBudgetItemDto>();
        foreach (var row in Budget)
        {
            if (NumberText.TryParseMoney(row.Amount, out var amount) && amount > 0)
            {
                items.Add(new ProposalBudgetItemDto(row.Category, amount));
            }
        }

        BudgetError = Budget.Count == 0 || items.Count != Budget.Count
                      || items.Select(i => i.Category).Distinct().Count() != items.Count
            ? "Add at least one line; each category once, with an amount above 0."
            : null;

        var milestones = new List<ProposalMilestoneDto>();
        foreach (var row in Milestones)
        {
            if (CodePattern().IsMatch(row.Code.Trim()) && row.Title.Trim() is { Length: > 0 and <= 200 } name
                && int.TryParse(row.TargetMonth.Trim(), out var month) && month >= 1 && month <= duration)
            {
                milestones.Add(new ProposalMilestoneDto(row.Code.Trim(), name, month));
            }
        }

        MilestoneError = Milestones.Count is < 1 or > 20 || milestones.Count != Milestones.Count
                         || milestones.Select(m => m.Code).Distinct().Count() != milestones.Count
            ? "1 to 20 milestones with a unique code (such as M1), a title and a month within the duration."
            : null;

        string[] fields = [nameof(SelectedCall), nameof(Title), nameof(Field), nameof(Duration), nameof(Keywords), nameof(PiName)];
        if (BudgetError is not null || MilestoneError is not null || fields.Any(f => GetErrors(f).Cast<string>().Any()))
        {
            return null;
        }

        return new CreateProposalRequest(
            _stored?.CallId ?? SelectedCall!.CallId, title, Field!.Value!, duration, items, keywords, milestones,
            NeedsPi ? _piResearcherId : null);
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
            foreach (var (field, property) in new[]
                     {
                         ("callId", nameof(SelectedCall)), ("title", nameof(Title)), ("researchField", nameof(Field)),
                         ("durationMonths", nameof(Duration)), ("keywords", nameof(Keywords)), ("piResearcherId", nameof(PiName)),
                     })
            {
                if (ex.FieldErrors.TryGetValue(field, out var messages))
                {
                    SetErrors(property, messages);
                }
            }

            // Always shown below the tabs, because the field may be on another tab.
            Show(ex.ErrorCode == "ERR_CONCURRENCY_CONFLICT" ? ex.Message + " Use Reload." : ex.Message, isError: true);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            Show($"The file could not be saved: {ex.Message}", isError: true);
        }
    }

    private bool Blocked(bool condition, string reason)
    {
        if (condition)
        {
            Show(reason, isError: true);
        }

        return condition;
    }

    private bool Has(string role) => _user.Roles.Contains(role);

    private void Show(string message, bool isError = false) => (Message, IsError) = (message, isError);

    [GeneratedRegex(@"^[A-Z0-9][A-Z0-9\-_]{1,49}$")]
    private static partial Regex CodePattern();
}
