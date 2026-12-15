using CommunityToolkit.Mvvm.ComponentModel;
using Rpms.Contracts.Common;
using Rpms.Contracts.History;
using Rpms.Wpf.Api;
using Rpms.Wpf.Common;
using Rpms.Wpf.Proposals;

namespace Rpms.Wpf.Reviews;

/// <summary>The detail panel of one record on SCR-04 and SCR-05: messages, API errors and status history.</summary>
public abstract partial class DetailViewModel(ApiClient api) : ValidatableViewModel
{
    [ObservableProperty]
    private IReadOnlyList<HistoryRow> _history = [];

    [ObservableProperty]
    private string? _message;

    [ObservableProperty]
    private bool _isError;

    protected ApiClient Api { get; } = api;

    public abstract int RecordId { get; }

    /// <summary>True when something was typed that is not saved yet.</summary>
    public virtual bool IsDirty => false;

    /// <summary>The camelCase request field names of the API and the properties that show their errors.</summary>
    protected virtual IReadOnlyDictionary<string, string> ApiFields { get; } = new Dictionary<string, string>();

    protected async Task LoadHistoryAsync(string entityType, int entityId)
    {
        var page = await Api.GetAsync<PagedResult<HistoryEntryResponse>>(
            $"history?entityType={entityType}&entityId={entityId}&pageSize=100&sortDir=desc");
        History = page.Items.Select(h => new HistoryRow(
            h.ChangedAt.ToLocalTime(),
            h.FromStatus is null ? h.ToStatus : $"{h.FromStatus} → {h.ToStatus}",
            h.ChangedByName ?? (h.ChangedBy is { } id ? $"Account {id}" : "—"),
            h.Note)).ToList();
    }

    protected async Task RunAsync(Func<Task> work)
    {
        Message = null;
        foreach (var property in ApiFields.Values)
        {
            SetErrors(property);
        }

        try
        {
            await work();
        }
        catch (ApiException ex)
        {
            foreach (var (field, property) in ApiFields)
            {
                if (ex.FieldErrors.TryGetValue(field, out var messages))
                {
                    SetErrors(property, messages);
                }
            }

            Show(ex.Message, isError: true);
        }
    }

    protected void Show(string message, bool isError = false) => (Message, IsError) = (message, isError);
}
