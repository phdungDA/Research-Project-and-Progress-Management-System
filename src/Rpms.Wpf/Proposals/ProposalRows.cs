using CommunityToolkit.Mvvm.ComponentModel;
using Rpms.Wpf.Calls;

namespace Rpms.Wpf.Proposals;

/// <summary>One budget line being edited.</summary>
public partial class BudgetRow : ObservableObject
{
    [ObservableProperty]
    private string _category = string.Empty;

    [ObservableProperty]
    private string _amount = string.Empty;

    /// <summary>BudgetCategoryType of proposal_metadata.xsd.</summary>
    public static IReadOnlyList<string> Categories { get; } =
        ["PERSONNEL", "EQUIPMENT", "MATERIALS", "TRAVEL", "PUBLICATION", "OTHER"];
}

/// <summary>One planned milestone being edited.</summary>
public partial class MilestoneRow : ObservableObject
{
    [ObservableProperty]
    private string _code = string.Empty;

    [ObservableProperty]
    private string _title = string.Empty;

    [ObservableProperty]
    private string _targetMonth = string.Empty;
}

/// <summary>A status change, with the time in the computer's time zone.</summary>
public sealed record HistoryRow(DateTime ChangedAt, string Change, string ChangedBy, string? Note);

/// <summary>The 6 research fields as filter and form options.</summary>
public static class ResearchFields
{
    public static IReadOnlyList<StatusOption> All { get; } =
    [
        new("Natural sciences", "NATURAL_SCIENCES"),
        new("Engineering and technology", "ENGINEERING_TECHNOLOGY"),
        new("Medical and health sciences", "MEDICAL_HEALTH_SCIENCES"),
        new("Agricultural sciences", "AGRICULTURAL_SCIENCES"),
        new("Social sciences", "SOCIAL_SCIENCES"),
        new("Humanities", "HUMANITIES"),
    ];
}
