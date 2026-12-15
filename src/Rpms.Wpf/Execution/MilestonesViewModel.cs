using System.Text.RegularExpressions;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Rpms.Contracts.Milestones;
using Rpms.Wpf.Api;

namespace Rpms.Wpf.Execution;

/// <summary>
/// SCR-06 milestones of one project: the PI adds, edits and deletes them, members update the percentage. Changes are
/// offered only while the project is ACTIVE (BR-10); the API rejects them otherwise.
/// </summary>
public sealed partial class MilestonesViewModel : PanelViewModel
{
    private static readonly Regex CodePattern = new("^[A-Z0-9][A-Z0-9\\-_]{1,49}$");

    private readonly ApiClient _api;
    private readonly int _projectId;
    private readonly ExecutionRoles _roles;
    private readonly bool _isActive;
    private readonly Func<string, bool> _confirm;
    private bool _loading;

    [ObservableProperty]
    private IReadOnlyList<MilestoneResponse> _items = [];

    [ObservableProperty]
    private MilestoneResponse? _selected;

    [ObservableProperty]
    private string _code = string.Empty;

    [ObservableProperty]
    private string _title = string.Empty;

    [ObservableProperty]
    private DateTime? _dueDate;

    [ObservableProperty]
    private string _progressText = string.Empty;

    public MilestonesViewModel(ApiClient api, int projectId, ExecutionRoles roles, bool isActive, Func<string, bool> confirm)
    {
        (_api, _projectId, _roles, _isActive, _confirm) = (api, projectId, roles, isActive, confirm);
    }

    /// <summary>Add, edit and delete: the PI of an ACTIVE project.</summary>
    public bool CanPlan => _roles.IsPi && _isActive;

    /// <summary>The percentage: a Researcher or the PI of an ACTIVE project, with a milestone selected.</summary>
    public bool CanUpdateProgress => _roles.IsMember && _isActive && Selected is not null;

    public bool CanDelete => CanPlan && Selected is not null;

    /// <summary>The due date of a COMPLETED milestone is locked (SRS 2.2).</summary>
    public bool IsDueDateLocked => Selected?.Status == "COMPLETED";

    public bool IsDueDateEditable => CanPlan && !IsDueDateLocked;

    public bool IsEditing => Selected is not null;

    public string FormTitle => Selected is null ? "New milestone" : $"Milestone {Selected.Code}";

    /// <summary>True when a new milestone has been typed and not saved.</summary>
    public bool IsDirty => CanPlan && Selected is null && (Code.Length > 0 || Title.Length > 0 || DueDate is not null);

    protected override IReadOnlyDictionary<string, string> ApiFields { get; } = new Dictionary<string, string>
    {
        ["code"] = nameof(Code),
        ["title"] = nameof(Title),
        ["dueDate"] = nameof(DueDate),
        ["completionPct"] = nameof(ProgressText),
    };

    public Task LoadAsync() => RunAsync(ReloadAsync);

    private async Task ReloadAsync()
    {
        var id = Selected?.MilestoneId;
        var page = await _api.GetMilestonesAsync(_projectId);
        Items = page.Items;
        Select(Items.FirstOrDefault(m => m.MilestoneId == id));
    }

    partial void OnSelectedChanged(MilestoneResponse? value)
    {
        if (!_loading)
        {
            FillForm(value);
        }

        NotifyFlags();
    }

    partial void OnCodeChanged(string value) => Check(nameof(Code), CodeError(value));

    partial void OnTitleChanged(string value) => Check(nameof(Title), TitleError(value));

    partial void OnDueDateChanged(DateTime? value) => Check(nameof(DueDate), DueDateError(value));

    partial void OnProgressTextChanged(string value) => Check(nameof(ProgressText), ProgressError(value, out _));

    private void FillForm(MilestoneResponse? milestone)
    {
        _loading = true;
        Code = milestone?.Code ?? string.Empty;
        Title = milestone?.Title ?? string.Empty;
        DueDate = milestone?.DueDate.ToDateTime(TimeOnly.MinValue);
        ProgressText = milestone?.CompletionPct.ToString() ?? string.Empty;
        _loading = false;
        foreach (var property in ApiFields.Values)
        {
            SetErrors(property);
        }
    }

    private void Select(MilestoneResponse? milestone)
    {
        if (ReferenceEquals(Selected, milestone))
        {
            FillForm(milestone);
            NotifyFlags();
            return;
        }

        Selected = milestone;
    }

    private void NotifyFlags()
    {
        OnPropertyChanged(nameof(CanUpdateProgress));
        OnPropertyChanged(nameof(CanDelete));
        OnPropertyChanged(nameof(IsDueDateLocked));
        OnPropertyChanged(nameof(IsDueDateEditable));
        OnPropertyChanged(nameof(IsEditing));
        OnPropertyChanged(nameof(FormTitle));
        OnPropertyChanged(nameof(IsDirty));
    }

    [RelayCommand]
    private void New()
    {
        Select(null);
        Message = null;
    }

    [RelayCommand]
    private Task SaveAsync()
    {
        var valid = Check(nameof(Code), CodeError(Code)) & Check(nameof(Title), TitleError(Title))
            & Check(nameof(DueDate), DueDateError(DueDate));
        if (!valid || !CanPlan)
        {
            return Task.CompletedTask;
        }

        var request = new MilestoneRequest(Code.Trim(), Title.Trim(), DateOnly.FromDateTime(DueDate!.Value));
        return RunAsync(async () =>
        {
            var saved = Selected is { } current
                ? await _api.UpdateMilestoneAsync(current.MilestoneId, request)
                : await _api.CreateMilestoneAsync(_projectId, request);
            _loading = true;
            Selected = null;
            _loading = false;
            await ReloadAsync();
            Select(Items.FirstOrDefault(m => m.MilestoneId == saved.MilestoneId));
            Show($"Milestone {saved.Code} saved.");
        });
    }

    [RelayCommand]
    private Task DeleteAsync()
    {
        if (Selected is not { } milestone || !CanDelete
            || !_confirm($"Delete milestone {milestone.Code}? This cannot be undone."))
        {
            return Task.CompletedTask;
        }

        return RunAsync(async () =>
        {
            await _api.DeleteMilestoneAsync(milestone.MilestoneId);
            Select(null);
            await ReloadAsync();
            Show($"Milestone {milestone.Code} deleted.");
        });
    }

    [RelayCommand]
    private Task UpdateProgressAsync()
    {
        if (Selected is not { } milestone || !Check(nameof(ProgressText), ProgressError(ProgressText, out var percent)))
        {
            return Task.CompletedTask;
        }

        return RunAsync(async () =>
        {
            var updated = await _api.UpdateMilestoneProgressAsync(milestone.MilestoneId, new MilestoneProgressRequest(percent));
            await ReloadAsync();
            Select(Items.FirstOrDefault(m => m.MilestoneId == updated.MilestoneId));
            Show($"Milestone {updated.Code} is {updated.CompletionPct}% ({updated.Status}).");
        });
    }

    private static string? CodeError(string value) =>
        CodePattern.IsMatch(value.Trim()) ? null : "Code is 2-50 characters: capital letters, digits, '-' or '_', for example M1.";

    private static string? TitleError(string value) =>
        value.Trim().Length == 0 ? "Title is required." : value.Trim().Length > 200 ? "Title is at most 200 characters." : null;

    private static string? DueDateError(DateTime? value) => value is null ? "Due date is required." : null;

    private static string? ProgressError(string text, out int percent)
    {
        percent = 0;
        return int.TryParse(text.Trim(), out percent) && percent is >= 0 and <= 100
            ? null
            : "Enter a whole number from 0 to 100.";
    }
}
