using CommunityToolkit.Mvvm.ComponentModel;

namespace Rpms.Wpf.Calls;

/// <summary>One editable criterion line. Numbers are kept as typed so that a half-typed value is not lost.</summary>
public partial class CriterionRow : ObservableObject
{
    [ObservableProperty]
    private string _name = string.Empty;

    [ObservableProperty]
    private string _description = string.Empty;

    [ObservableProperty]
    private string _weight = string.Empty;

    [ObservableProperty]
    private string _maxScore = string.Empty;
}

/// <summary>An account on the committee, or one that can be added to it.</summary>
public sealed record CommitteeEntry(int UserId, string Name, string? Email)
{
    public string Label => string.IsNullOrEmpty(Email) ? Name : $"{Name} ({Email})";
}
