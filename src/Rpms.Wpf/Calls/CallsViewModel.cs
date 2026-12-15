using System.Windows;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Rpms.Contracts.Calls;
using Rpms.Contracts.Common;
using Rpms.Wpf.Api;

namespace Rpms.Wpf.Calls;

public sealed record StatusOption(string Label, string? Value);

/// <summary>
/// SCR-02 list of calls with server-side search, filters, sorting and paging; the selected call is shown in
/// <see cref="Editor"/>. The API returns only the calls the user may see (SRS 4.4).
/// </summary>
public partial class CallsViewModel : ObservableObject
{
    public const int PageSize = 20;

    private readonly ApiClient _api;
    private readonly bool _isOffice;
    private readonly Func<string, bool> _confirm;
    private int _listNumber;
    private int _detailNumber;
    private bool _keepSelection;

    [ObservableProperty]
    private IReadOnlyList<CallSummaryResponse> _calls = [];

    [ObservableProperty]
    private CallSummaryResponse? _selectedCall;

    [ObservableProperty]
    private CallEditorViewModel? _editor;

    [ObservableProperty]
    private string _search = string.Empty;

    [ObservableProperty]
    private string _fiscalYear = string.Empty;

    [ObservableProperty]
    private StatusOption _statusFilter;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(PageText))]
    [NotifyCanExecuteChangedFor(nameof(PreviousPageCommand), nameof(NextPageCommand))]
    private int _page = 1;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(PageText))]
    [NotifyCanExecuteChangedFor(nameof(PreviousPageCommand), nameof(NextPageCommand))]
    private int _totalPages;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(PageText))]
    private int _totalCount;

    [ObservableProperty]
    private string? _listError;

    public CallsViewModel(ApiClient api, bool isOffice, Func<string, bool>? confirm = null)
    {
        _api = api;
        _isOffice = isOffice;
        _confirm = confirm ?? (question => MessageBox.Show(
            question, "RPMS", MessageBoxButton.YesNo, MessageBoxImage.Question) == MessageBoxResult.Yes);
        StatusFilters = [new("All statuses", null), new("Draft", "DRAFT"), new("Published", "PUBLISHED"), new("Closed", "CLOSED")];
        _statusFilter = StatusFilters[0];
    }

    public IReadOnlyList<StatusOption> StatusFilters { get; }

    public bool CanCreate => _isOffice;

    /// <summary>The column the server sorts by, as the API names it.</summary>
    public string SortBy { get; private set; } = "createdAt";

    public bool SortDescending { get; private set; } = true;

    public string PageText => $"Page {Page} of {Math.Max(TotalPages, 1)} · Calls: {TotalCount}";

    public Task SortAsync(string sortBy, bool descending)
    {
        (SortBy, SortDescending, Page) = (sortBy, descending, 1);
        return LoadAsync();
    }

    [RelayCommand]
    private Task RefreshAsync() => LoadAsync();

    [RelayCommand]
    private Task SearchCallsAsync()
    {
        Page = 1;
        return LoadAsync();
    }

    [RelayCommand(CanExecute = nameof(CanGoBack))]
    private Task PreviousPageAsync()
    {
        Page--;
        return LoadAsync();
    }

    [RelayCommand(CanExecute = nameof(CanGoForward))]
    private Task NextPageAsync()
    {
        Page++;
        return LoadAsync();
    }

    private bool CanGoBack() => Page > 1;

    private bool CanGoForward() => Page < TotalPages;

    [RelayCommand]
    private void NewCall()
    {
        if (!_isOffice || !MayDiscardEdits())
        {
            return;
        }

        _detailNumber++;
        Select(null);
        Editor = CreateEditor(null);
    }

    /// <summary>The user picked another row (list reloads go through <see cref="Select"/> instead).</summary>
    partial void OnSelectedCallChanged(CallSummaryResponse? oldValue, CallSummaryResponse? newValue)
    {
        if (_keepSelection || newValue is null || newValue.CallId == Editor?.CallId)
        {
            return;
        }

        if (!MayDiscardEdits())
        {
            // The grid is still handling the click, so the selection is put back afterwards.
            SynchronizationContext.Current?.Post(_ => Select(oldValue), null);
            return;
        }

        _ = OpenAsync(newValue.CallId);
    }

    public async Task OpenAsync(int callId)
    {
        var number = ++_detailNumber;
        try
        {
            ListError = null;
            var detail = await _api.GetAsync<CallDetailResponse>($"calls/{callId}");
            if (number == _detailNumber)
            {
                var editor = CreateEditor(detail);
                Editor = editor;
                await editor.LoadHistoryAsync();
            }
        }
        catch (ApiException ex)
        {
            ListError = ex.Message;
        }
    }

    private CallEditorViewModel CreateEditor(CallDetailResponse? call) =>
        new(_api, _isOffice, call, _confirm, OnCallChangedAsync);

    private bool MayDiscardEdits() => Editor is not { IsDirty: true } || _confirm("Discard the changes you have not saved?");

    private async Task OnCallChangedAsync(int? callId)
    {
        if (callId is null)
        {
            Editor = null;
        }

        await LoadAsync();
    }

    private void Select(CallSummaryResponse? call)
    {
        _keepSelection = true;
        SelectedCall = call;
        _keepSelection = false;
    }

    private async Task LoadAsync()
    {
        var number = ++_listNumber;
        var query = $"calls?page={Page}&pageSize={PageSize}&sortBy={SortBy}&sortDir={(SortDescending ? "desc" : "asc")}";
        if (!string.IsNullOrWhiteSpace(Search))
        {
            query += $"&search={Uri.EscapeDataString(Search.Trim())}";
        }

        if (StatusFilter.Value is { } status)
        {
            query += $"&status={status}";
        }

        if (!string.IsNullOrWhiteSpace(FiscalYear))
        {
            if (!int.TryParse(FiscalYear.Trim(), out var year) || year is < 2000 or > 2100)
            {
                ListError = "The fiscal year is a number from 2000 to 2100.";
                return;
            }

            query += $"&fiscalYear={year}";
        }

        try
        {
            ListError = null;
            var result = await _api.GetAsync<PagedResult<CallSummaryResponse>>(query);
            if (number != _listNumber)
            {
                return; // a newer request is on its way
            }

            Calls = result.Items;
            TotalCount = result.TotalCount;
            TotalPages = result.TotalPages;
            Select(Calls.FirstOrDefault(c => c.CallId == Editor?.CallId));
        }
        catch (ApiException ex)
        {
            ListError = ex.Message;
        }
    }
}
