using System.IO;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using System.Windows;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Microsoft.Win32;
using Rpms.Contracts.Auth;
using Rpms.Contracts.Calls;
using Rpms.Contracts.Common;
using Rpms.Contracts.Proposals;
using Rpms.Wpf.Api;
using Rpms.Wpf.Auth;
using Rpms.Wpf.Calls;

namespace Rpms.Wpf.Proposals;

/// <summary>
/// SCR-03 list of proposals with server-side search, filters, sorting and paging, and XML import. The API returns
/// only the proposals in the caller's scope (SRS 4.4).
/// </summary>
public partial class ProposalsViewModel : ObservableObject
{
    public const int PageSize = 20;
    private const int MaxXmlBytes = 1024 * 1024;

    private readonly ApiClient _api;
    private readonly CurrentUserResponse _user;
    private readonly Func<string, bool> _confirm;
    private readonly Func<string?> _pickXmlFile;
    private readonly Func<string, string?> _pickSavePath;
    private IReadOnlyList<CallSummaryResponse> _openCalls = [];
    private int _listNumber;
    private int _detailNumber;
    private bool _keepSelection;

    [ObservableProperty]
    private IReadOnlyList<ProposalSummaryResponse> _proposals = [];

    [ObservableProperty]
    private ProposalSummaryResponse? _selectedProposal;

    [ObservableProperty]
    private ProposalEditorViewModel? _editor;

    [ObservableProperty]
    private string _search = string.Empty;

    [ObservableProperty]
    private StatusOption _statusFilter;

    [ObservableProperty]
    private StatusOption _fieldFilter;

    [ObservableProperty]
    private IReadOnlyList<StatusOption> _callFilters = [new("All calls", null)];

    [ObservableProperty]
    private StatusOption? _callFilter;

    [ObservableProperty]
    private DateTime? _from;

    [ObservableProperty]
    private DateTime? _to;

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

    /// <summary>The XSD errors of the last rejected file, by line and column.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasXmlErrors))]
    private IReadOnlyList<XmlError> _xmlErrors = [];

    public ProposalsViewModel(
        ApiClient api,
        CurrentUserResponse user,
        Func<string, bool>? confirm = null,
        Func<string?>? pickXmlFile = null,
        Func<string, string?>? pickSavePath = null)
    {
        (_api, _user) = (api, user);
        _confirm = confirm ?? (question => MessageBox.Show(
            question, "RPMS", MessageBoxButton.YesNo, MessageBoxImage.Question) == MessageBoxResult.Yes);
        _pickXmlFile = pickXmlFile ?? (() =>
        {
            var dialog = new OpenFileDialog { Filter = "XML files (*.xml)|*.xml" };
            return dialog.ShowDialog() == true ? dialog.FileName : null;
        });
        _pickSavePath = pickSavePath ?? (name =>
        {
            var dialog = new SaveFileDialog { Filter = "XML files (*.xml)|*.xml", FileName = name };
            return dialog.ShowDialog() == true ? dialog.FileName : null;
        });

        StatusFilters =
        [
            new("All statuses", null), new("Draft", "DRAFT"), new("Submitted", "SUBMITTED"),
            new("Under review", "UNDER_REVIEW"), new("Revision required", "REVISION_REQUIRED"),
            new("Approved", "APPROVED"), new("Rejected", "REJECTED"), new("Cancelled", "CANCELLED"),
        ];
        FieldFilters = [new("All fields", null), .. ResearchFields.All];
        _statusFilter = StatusFilters[0];
        _fieldFilter = FieldFilters[0];
        _callFilter = CallFilters[0];
    }

    public IReadOnlyList<StatusOption> StatusFilters { get; }

    public IReadOnlyList<StatusOption> FieldFilters { get; }

    public bool CanCreate => Has(RoleNames.Researcher) || Has(RoleNames.PrincipalInvestigator);

    public bool CanImport => Has(RoleNames.PrincipalInvestigator) || Has(RoleNames.ResearchOffice);

    public bool HasXmlErrors => XmlErrors.Count > 0;

    /// <summary>The column the server sorts by, as the API names it.</summary>
    public string SortBy { get; private set; } = "createdAt";

    public bool SortDescending { get; private set; } = true;

    public string PageText => $"Page {Page} of {Math.Max(TotalPages, 1)} · Proposals: {TotalCount}";

    public Task SortAsync(string sortBy, bool descending)
    {
        (SortBy, SortDescending, Page) = (sortBy, descending, 1);
        return LoadAsync();
    }

    [RelayCommand]
    private async Task RefreshAsync()
    {
        await LoadCallsAsync();
        await LoadAsync();
    }

    [RelayCommand]
    private Task SearchProposalsAsync()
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
    private void NewProposal()
    {
        if (!CanCreate || !MayDiscardEdits())
        {
            return;
        }

        _detailNumber++;
        Select(null);
        Editor = CreateEditor(null);
    }

    [RelayCommand]
    private async Task ImportXmlAsync()
    {
        if (!CanImport || !MayDiscardEdits() || _pickXmlFile() is not { } path)
        {
            return;
        }

        ListError = null;
        XmlErrors = [];
        try
        {
            if (new FileInfo(path).Length > MaxXmlBytes)
            {
                ListError = "The XML file is larger than 1 MB.";
                return;
            }

            using var content = new ByteArrayContent(await File.ReadAllBytesAsync(path));
            content.Headers.ContentType = new MediaTypeHeaderValue("application/xml");
            using var form = new MultipartFormDataContent { { content, "file", Path.GetFileName(path) } };
            using var request = new HttpRequestMessage(HttpMethod.Post, "proposals/import-xml") { Content = form };
            using var response = await _api.SendAsync(request);
            var created = await response.Content.ReadFromJsonAsync<ProposalDetailResponse>(JsonSerializerOptions.Web);

            await OpenAsync(created!.ProposalId);
            await LoadAsync();
            Editor?.ShowImported();
        }
        catch (ApiException ex)
        {
            XmlErrors = ex.XmlErrors;
            ListError = ex.XmlErrors.Count > 0 ? "The file does not match the XML schema. Nothing was imported." : ex.Message;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            ListError = $"The file could not be read: {ex.Message}";
        }
    }

    partial void OnSelectedProposalChanged(ProposalSummaryResponse? oldValue, ProposalSummaryResponse? newValue)
    {
        if (_keepSelection || newValue is null || newValue.ProposalId == Editor?.ProposalId)
        {
            return;
        }

        if (!MayDiscardEdits())
        {
            // The grid is still handling the click, so the selection is put back afterwards.
            SynchronizationContext.Current?.Post(_ => Select(oldValue), null);
            return;
        }

        _ = OpenAsync(newValue.ProposalId);
    }

    public async Task OpenAsync(int proposalId)
    {
        var number = ++_detailNumber;
        try
        {
            ListError = null;
            var detail = await _api.GetAsync<ProposalDetailResponse>($"proposals/{proposalId}");
            if (number == _detailNumber)
            {
                Editor = CreateEditor(detail);
                await Editor.LoadExtrasAsync();
            }
        }
        catch (ApiException ex)
        {
            ListError = ex.Message;
        }
    }

    private ProposalEditorViewModel CreateEditor(ProposalDetailResponse? proposal) =>
        new(_api, _user, proposal, _openCalls, _confirm, OnProposalChangedAsync, _pickSavePath);

    private bool MayDiscardEdits() => Editor is not { IsDirty: true } || _confirm("Discard the changes you have not saved?");

    private async Task OnProposalChangedAsync(int? proposalId)
    {
        if (proposalId is null)
        {
            Editor = null;
        }

        await LoadAsync();
    }

    private void Select(ProposalSummaryResponse? proposal)
    {
        _keepSelection = true;
        SelectedProposal = proposal;
        _keepSelection = false;
    }

    /// <summary>The calls for the filter, and the published ones for a new proposal.</summary>
    private async Task LoadCallsAsync()
    {
        try
        {
            var calls = await _api.GetAsync<PagedResult<CallSummaryResponse>>("calls?pageSize=100&sortBy=code&sortDir=desc");
            _openCalls = calls.Items.Where(c => c.Status == "PUBLISHED").ToList();
            var selected = CallFilter?.Value;
            CallFilters = [new("All calls", null), .. calls.Items.Select(c => new StatusOption(c.Code, c.CallId.ToString()))];
            CallFilter = CallFilters.FirstOrDefault(f => f.Value == selected) ?? CallFilters[0];
        }
        catch (ApiException)
        {
            // Reviewers have no access to calls; the proposal list works without this filter.
        }
    }

    private async Task LoadAsync()
    {
        var number = ++_listNumber;
        var query = $"proposals?page={Page}&pageSize={PageSize}&sortBy={SortBy}&sortDir={(SortDescending ? "desc" : "asc")}";
        if (!string.IsNullOrWhiteSpace(Search))
        {
            query += $"&search={Uri.EscapeDataString(Search.Trim())}";
        }

        if (StatusFilter.Value is { } status)
        {
            query += $"&status={status}";
        }

        if (FieldFilter.Value is { } field)
        {
            query += $"&researchField={field}";
        }

        if (CallFilter?.Value is { } callId)
        {
            query += $"&callId={callId}";
        }

        if (From is { } from)
        {
            query += $"&from={from:yyyy-MM-dd}";
        }

        if (To is { } to)
        {
            query += $"&to={to:yyyy-MM-dd}";
        }

        try
        {
            ListError = null;
            var result = await _api.GetAsync<PagedResult<ProposalSummaryResponse>>(query);
            if (number != _listNumber)
            {
                return; // a newer request is on its way
            }

            Proposals = result.Items;
            TotalCount = result.TotalCount;
            TotalPages = result.TotalPages;
            Select(Proposals.FirstOrDefault(p => p.ProposalId == Editor?.ProposalId));
        }
        catch (ApiException ex)
        {
            ListError = ex.Message;
        }
    }

    private bool Has(string role) => _user.Roles.Contains(role);
}
