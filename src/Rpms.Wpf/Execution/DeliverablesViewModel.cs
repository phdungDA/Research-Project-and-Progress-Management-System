using System.IO;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Rpms.Contracts.Deliverables;
using Rpms.Wpf.Api;
using Rpms.Wpf.Calls;

namespace Rpms.Wpf.Execution;

/// <summary>
/// SCR-06 deliverables of one project: members upload and resubmit files, everyone opens them, the Research Office
/// verifies or rejects with a reason. The file is checked on the client first (at most 20 MB, PDF/DOCX/ZIP/CSV).
/// </summary>
public sealed partial class DeliverablesViewModel : PanelViewModel
{
    public const long MaxFileBytes = 20 * 1024 * 1024;

    private static readonly string[] AllowedExtensions = [".pdf", ".docx", ".zip", ".csv"];
    private static readonly StatusOption NoMilestone = new("(none)", null);

    private readonly ApiClient _api;
    private readonly int _projectId;
    private readonly ExecutionRoles _roles;
    private readonly bool _isActive;
    private readonly Action<string> _openUrl;
    private bool _loading;

    [ObservableProperty]
    private IReadOnlyList<DeliverableResponse> _items = [];

    [ObservableProperty]
    private DeliverableResponse? _selected;

    [ObservableProperty]
    private string _title = string.Empty;

    [ObservableProperty]
    private StatusOption? _type;

    [ObservableProperty]
    private StatusOption _milestone = NoMilestone;

    [ObservableProperty]
    private bool _isRequired;

    [ObservableProperty]
    private string _filePath = string.Empty;

    [ObservableProperty]
    private string _reason = string.Empty;

    [ObservableProperty]
    private IReadOnlyList<StatusOption> _milestones = [NoMilestone];

    public DeliverablesViewModel(
        ApiClient api, int projectId, ExecutionRoles roles, bool isActive, Action<string>? openUrl = null)
    {
        (_api, _projectId, _roles, _isActive) = (api, projectId, roles, isActive);
        _openUrl = openUrl ?? OpenInBrowser;
        SelectedHistory = new StatusHistoryViewModel(api, "DELIVERABLE");
    }

    /// <summary>The status history of the selected deliverable (SRS 6.1).</summary>
    public StatusHistoryViewModel SelectedHistory { get; }

    public IReadOnlyList<StatusOption> Types { get; } =
        [new("Report", "REPORT"), new("Paper", "PAPER"), new("Software", "SOFTWARE"), new("Dataset", "DATASET")];

    public bool CanUpload => _roles.IsMember && _isActive;

    /// <summary>A REJECTED deliverable is submitted again by a member (REJECTED → SUBMITTED).</summary>
    public bool CanResubmit => CanUpload && Selected?.Status == "REJECTED";

    public bool CanDownload => Selected is not null;

    /// <summary>The Research Office decides on a SUBMITTED deliverable.</summary>
    public bool CanVerify => _roles.IsResearchOffice && _isActive && Selected?.Status == "SUBMITTED";

    public string FileHint => "PDF, DOCX, ZIP or CSV, at most 20 MB.";

    protected override IReadOnlyDictionary<string, string> ApiFields { get; } = new Dictionary<string, string>
    {
        ["title"] = nameof(Title),
        ["type"] = nameof(Type),
        ["file"] = nameof(FilePath),
        ["reason"] = nameof(Reason),
        ["status"] = nameof(Reason),
    };

    public Task LoadAsync() => RunAsync(ReloadAsync);

    private async Task ReloadAsync()
    {
        var id = Selected?.DeliverableId;
        var milestones = await _api.GetMilestonesAsync(_projectId);
        Milestones = [NoMilestone, .. milestones.Items.Select(m => new StatusOption($"{m.Code} · {m.Title}", m.MilestoneId.ToString()))];
        var page = await _api.GetDeliverablesAsync(_projectId);
        Items = page.Items;
        Selected = Items.FirstOrDefault(d => d.DeliverableId == id);
        NotifyFlags();
    }

    partial void OnSelectedChanged(DeliverableResponse? value)
    {
        if (value is not null && !_loading)
        {
            // The text fields of a resubmission start from the current values.
            Title = value.Title;
            Type = Types.FirstOrDefault(t => t.Value == value.Type);
            Milestone = Milestones.FirstOrDefault(m => m.Value == value.MilestoneId?.ToString()) ?? NoMilestone;
            IsRequired = value.IsRequired;
        }

        NotifyFlags();
        _ = SelectedHistory.LoadAsync(value?.DeliverableId);
    }

    partial void OnTitleChanged(string value) => Check(nameof(Title), TitleError(value));

    partial void OnTypeChanged(StatusOption? value) => Check(nameof(Type), TypeError(value));

    partial void OnFilePathChanged(string value) => Check(nameof(FilePath), value.Length == 0 ? null : FileError(value));

    partial void OnReasonChanged(string value) => Check(nameof(Reason), value.Length > 1000 ? "Reason is at most 1000 characters." : null);

    private void NotifyFlags()
    {
        OnPropertyChanged(nameof(CanResubmit));
        OnPropertyChanged(nameof(CanDownload));
        OnPropertyChanged(nameof(CanVerify));
    }

    /// <summary>Null when the file may be sent, otherwise what is wrong with it.</summary>
    public static string? FileError(string path)
    {
        if (string.IsNullOrWhiteSpace(path))
        {
            return "Choose a file.";
        }

        if (!AllowedExtensions.Contains(Path.GetExtension(path).ToLowerInvariant()))
        {
            return "Only PDF, DOCX, ZIP and CSV files can be uploaded.";
        }

        var file = new FileInfo(path);
        return !file.Exists ? "The file was not found."
            : file.Length == 0 ? "The file is empty."
            : file.Length > MaxFileBytes ? "The file is larger than 20 MB."
            : null;
    }

    private static string? TitleError(string value) =>
        value.Trim().Length == 0 ? "Title is required." : value.Trim().Length > 300 ? "Title is at most 300 characters." : null;

    private static string? TypeError(StatusOption? value) => value is null ? "Choose a type." : null;

    private bool FormIsValid() =>
        Check(nameof(Title), TitleError(Title)) & Check(nameof(Type), TypeError(Type))
        & Check(nameof(FilePath), FileError(FilePath));

    private int? MilestoneId => int.TryParse(Milestone.Value, out var id) ? id : null;

    [RelayCommand]
    private Task UploadAsync()
    {
        if (!CanUpload || !FormIsValid())
        {
            return Task.CompletedTask;
        }

        var form = new CreateDeliverableForm
        {
            Title = Title.Trim(), Type = Type!.Value, MilestoneId = MilestoneId, IsRequired = IsRequired,
        };
        return RunAsync(async () =>
        {
            var created = await _api.UploadDeliverableAsync(_projectId, form, FilePath);
            ClearForm();
            await ReloadAsync();
            Show($"“{created.Title}” uploaded and waiting for verification.");
        });
    }

    [RelayCommand]
    private Task ResubmitAsync()
    {
        if (Selected is not { } deliverable || !CanResubmit || !FormIsValid())
        {
            return Task.CompletedTask;
        }

        var form = new DeliverableForm { Title = Title.Trim(), Type = Type!.Value, MilestoneId = MilestoneId };
        return RunAsync(async () =>
        {
            var updated = await _api.ResubmitDeliverableAsync(deliverable.DeliverableId, form, FilePath);
            ClearForm();
            await ReloadAsync();
            Show($"“{updated.Title}” submitted again.");
        });
    }

    [RelayCommand]
    private Task DownloadAsync()
    {
        if (Selected is not { } deliverable)
        {
            return Task.CompletedTask;
        }

        return RunAsync(async () =>
        {
            var link = await _api.GetDeliverableFileAsync(deliverable.DeliverableId);
            _openUrl(link.Url);
            Show($"Opening {link.FileName}. The link works for 10 minutes.");
        });
    }

    [RelayCommand]
    private Task VerifyAsync() => DecideAsync("VERIFIED");

    [RelayCommand]
    private Task RejectAsync()
    {
        if (!Check(nameof(Reason), Reason.Trim().Length == 0 ? "A reason is required to reject." : null))
        {
            return Task.CompletedTask;
        }

        return DecideAsync("REJECTED");
    }

    private Task DecideAsync(string status)
    {
        if (Selected is not { } deliverable || !CanVerify)
        {
            return Task.CompletedTask;
        }

        var reason = status == "REJECTED" ? Reason.Trim() : null;
        return RunAsync(async () =>
        {
            var updated = await _api.VerifyDeliverableAsync(deliverable.DeliverableId, new VerifyDeliverableRequest(status, reason));
            Reason = string.Empty;
            await ReloadAsync();
            Show($"“{updated.Title}” is {updated.Status}.");
        });
    }

    private void ClearForm()
    {
        _loading = true;
        (Title, FilePath, IsRequired) = (string.Empty, string.Empty, false);
        Type = null;
        Milestone = NoMilestone;
        _loading = false;
        foreach (var property in new[] { nameof(Title), nameof(Type), nameof(FilePath) })
        {
            SetErrors(property);
        }
    }

    private static void OpenInBrowser(string url) =>
        System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(url) { UseShellExecute = true });
}
