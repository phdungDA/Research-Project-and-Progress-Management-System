using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Rpms.Contracts.Projects;
using Rpms.Wpf.Api;
using Rpms.Wpf.Calls;
using Rpms.Wpf.Reviews;

namespace Rpms.Wpf.Decisions;

/// <summary>
/// SCR-05: the final evaluation of a project (BR-05, BR-09). The API decides whether the project is ready and
/// computes the grade.
/// </summary>
public partial class EvaluationEditorViewModel : DetailViewModel
{
    private readonly int _projectId;
    private readonly Func<string, bool> _confirm;
    private readonly Func<Task> _changed;
    private ProjectDetailResponse? _project;

    [ObservableProperty]
    private string _score = string.Empty;

    [ObservableProperty]
    private string _comments = string.Empty;

    public EvaluationEditorViewModel(ApiClient api, int projectId, Func<string, bool> confirm, Func<Task> changed)
        : base(api)
    {
        (_projectId, _confirm, _changed) = (projectId, confirm, changed);
    }

    public override int RecordId => _projectId;

    public override bool IsDirty => CanEvaluate && (Score.Length > 0 || Comments.Length > 0);

    public string Heading => _project?.Project.Title ?? string.Empty;

    public string Summary => _project is { Project: var p }
        ? $"{p.ProjectCode} · {p.Status} · PI {p.PiName} ({p.OrgCode}) · {p.StartDate:yyyy-MM-dd} to "
          + $"{p.EndDate:yyyy-MM-dd} · approved {NumberText.Money(p.ApprovedBudget)} VND"
        : string.Empty;

    public bool CanEvaluate => _project?.Project.Status == "ACTIVE";

    public string EvaluationText => _project?.Evaluation is { } e
        ? $"Score {NumberText.Number(e.Score)} · grade {e.Grade} · by {e.CommitteeName} on "
          + $"{e.EvaluatedAt.ToLocalTime():yyyy-MM-dd}{Environment.NewLine}{e.Comments}"
        : _project?.CancelReason is { } reason ? $"Cancelled: {reason}" : string.Empty;

    protected override IReadOnlyDictionary<string, string> ApiFields { get; } = new Dictionary<string, string>
    {
        ["score"] = nameof(Score),
        ["comments"] = nameof(Comments),
    };

    public Task LoadDetailAsync() => RunAsync(ReloadAsync);

    partial void OnScoreChanged(string value) =>
        SetErrors(nameof(Score), value.Length == 0 || TryScore(out _) ? [] : ["Enter 0 to 100, at most 2 decimals."]);

    [RelayCommand]
    private Task EvaluateAsync() => RunAsync(async () =>
    {
        if (!TryScore(out var score))
        {
            SetErrors(nameof(Score), "Enter 0 to 100, at most 2 decimals.");
            Show("Enter the score.", isError: true);
            return;
        }

        if (!_confirm($"Record a score of {NumberText.Number(score)} for this project? It cannot be changed."))
        {
            return;
        }

        var comments = string.IsNullOrWhiteSpace(Comments) ? null : Comments.Trim();
        var evaluation = await Api.PostAsync<FinalEvaluationResponse>(
            $"projects/{_projectId}/evaluation", new FinalEvaluationRequest(score, comments));
        (Score, Comments) = (string.Empty, string.Empty);
        await ReloadAsync();
        await _changed();
        Show($"Evaluation recorded. Grade: {evaluation.Grade}.");
    });

    private bool TryScore(out decimal score) => NumberText.TryParseDecimal(Score, out score) && score <= 100;

    private async Task ReloadAsync()
    {
        _project = await Api.GetAsync<ProjectDetailResponse>($"projects/{_projectId}");
        await LoadHistoryAsync("PROJECT", _projectId);
        OnPropertyChanged(string.Empty); // every computed property above depends on the project
    }
}
