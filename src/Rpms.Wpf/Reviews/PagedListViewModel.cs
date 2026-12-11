using System.Windows;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Rpms.Contracts.Common;
using Rpms.Wpf.Api;

namespace Rpms.Wpf.Reviews;

/// <summary>A list whose paging and sorting run on the server (AGENTS.md section 11).</summary>
public interface IServerList
{
    string SortBy { get; }

    bool SortDescending { get; }

    Task SortAsync(string sortBy, bool descending);

    IAsyncRelayCommand RefreshCommand { get; }
}

/// <summary>
/// A server-side list with search and paging, and the detail of the selected row. Used by SCR-04 and SCR-05.
/// </summary>
public abstract partial class PagedListViewModel<T> : ObservableObject, IServerList
    where T : class
{
    public const int PageSize = 20;

    private int _listNumber;
    private int _detailNumber;
    private bool _keepSelection;

    [ObservableProperty]
    private IReadOnlyList<T> _items = [];

    [ObservableProperty]
    private T? _selected;

    [ObservableProperty]
    private DetailViewModel? _detail;

    [ObservableProperty]
    private string _search = string.Empty;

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

    protected PagedListViewModel(ApiClient api, string sortBy, bool descending, Func<string, bool>? confirm = null)
    {
        Api = api;
        SortBy = sortBy;
        SortDescending = descending;
        Confirm = confirm ?? Ask;
    }

    public string SortBy { get; private set; }

    public bool SortDescending { get; private set; }

    public string PageText => $"Page {Page} of {Math.Max(TotalPages, 1)} · {TotalCount} in total";

    protected ApiClient Api { get; }

    protected Func<string, bool> Confirm { get; }

    /// <summary>The endpoint of the list, for example "reviews".</summary>
    protected abstract string Endpoint { get; }

    /// <summary>The filters of this list, each starting with "&amp;".</summary>
    protected virtual string Filters => string.Empty;

    protected abstract int IdOf(T item);

    /// <summary>The loaded detail of one row; null for a list without a detail panel.</summary>
    protected virtual Task<DetailViewModel?> CreateDetailAsync(int id) => Task.FromResult<DetailViewModel?>(null);

    public Task SortAsync(string sortBy, bool descending)
    {
        (SortBy, SortDescending, Page) = (sortBy, descending, 1);
        return LoadAsync();
    }

    [RelayCommand]
    private Task RefreshAsync() => LoadAsync();

    [RelayCommand]
    private Task SearchAllAsync()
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

    partial void OnSelectedChanged(T? oldValue, T? newValue)
    {
        if (_keepSelection || newValue is null || IdOf(newValue) == Detail?.RecordId)
        {
            return;
        }

        if (Detail is { IsDirty: true } && !Confirm("Discard the changes you have not saved?"))
        {
            // The grid is still handling the click, so the selection is put back afterwards.
            SynchronizationContext.Current?.Post(_ => Select(oldValue), null);
            return;
        }

        _ = OpenAsync(IdOf(newValue));
    }

    public async Task OpenAsync(int id)
    {
        var number = ++_detailNumber;
        try
        {
            ListError = null;
            var detail = await CreateDetailAsync(id);
            if (number == _detailNumber)
            {
                Detail = detail;
            }
        }
        catch (ApiException ex)
        {
            ListError = ex.Message;
        }
    }

    public async Task LoadAsync()
    {
        var number = ++_listNumber;
        var query = $"{Endpoint}{(Endpoint.Contains('?') ? '&' : '?')}page={Page}&pageSize={PageSize}"
            + $"&sortBy={SortBy}&sortDir={(SortDescending ? "desc" : "asc")}{Filters}";
        if (!string.IsNullOrWhiteSpace(Search))
        {
            query += $"&search={Uri.EscapeDataString(Search.Trim())}";
        }

        try
        {
            ListError = null;
            var result = await FetchAsync(query);
            if (number != _listNumber)
            {
                return; // a newer request is on its way
            }

            Items = result.Items;
            TotalCount = result.TotalCount;
            TotalPages = result.TotalPages;
            Select(Items.FirstOrDefault(i => IdOf(i) == Detail?.RecordId));
        }
        catch (ApiException ex)
        {
            ListError = ex.Message;
        }
    }

    protected virtual Task<PagedResult<T>> FetchAsync(string query) => Api.GetAsync<PagedResult<T>>(query);

    private void Select(T? item)
    {
        _keepSelection = true;
        Selected = item;
        _keepSelection = false;
    }

    private static bool Ask(string question) =>
        MessageBox.Show(question, "RPMS", MessageBoxButton.YesNo, MessageBoxImage.Question) == MessageBoxResult.Yes;
}
