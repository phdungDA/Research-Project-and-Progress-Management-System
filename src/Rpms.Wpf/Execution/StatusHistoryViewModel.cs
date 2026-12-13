using CommunityToolkit.Mvvm.ComponentModel;
using Rpms.Contracts.Common;
using Rpms.Contracts.History;
using Rpms.Wpf.Api;
using Rpms.Wpf.Proposals;

namespace Rpms.Wpf.Execution;

/// <summary>
/// The status history of the record selected in a list of SCR-06 or SCR-07 (SRS 6.1): a deliverable or an expense.
/// A failure is shown in the history itself, so it does not replace the message of the panel.
/// </summary>
public sealed partial class StatusHistoryViewModel(ApiClient api, string entityType) : ObservableObject
{
    private int _loadNumber;

    [ObservableProperty]
    private IReadOnlyList<HistoryRow> _history = [];

    [ObservableProperty]
    private string? _error;

    /// <summary>Loads the history of one record, newest first; null clears it.</summary>
    public async Task LoadAsync(int? entityId)
    {
        var number = ++_loadNumber;
        Error = null;
        if (entityId is not { } id)
        {
            History = [];
            return;
        }

        try
        {
            var page = await api.GetAsync<PagedResult<HistoryEntryResponse>>(
                $"history?entityType={entityType}&entityId={id}&pageSize=100&sortDir=desc");
            if (number == _loadNumber)
            {
                History = page.Items.Select(h => new HistoryRow(
                    h.ChangedAt.ToLocalTime(),
                    h.FromStatus is null ? h.ToStatus : $"{h.FromStatus} → {h.ToStatus}",
                    h.ChangedByName ?? (h.ChangedBy is { } by ? $"Account {by}" : "—"),
                    h.Note)).ToList();
            }
        }
        catch (ApiException ex)
        {
            if (number == _loadNumber)
            {
                (History, Error) = ([], ex.Message);
            }
        }
    }
}
