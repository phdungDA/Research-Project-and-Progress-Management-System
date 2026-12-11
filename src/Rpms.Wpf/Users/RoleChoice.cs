using CommunityToolkit.Mvvm.ComponentModel;
using Rpms.Wpf.Auth;

namespace Rpms.Wpf.Users;

/// <summary>One check box of a role list.</summary>
public partial class RoleChoice : ObservableObject
{
    [ObservableProperty]
    private bool _isSelected;

    private RoleChoice(string name, string label) => (Name, Label) = (name, label);

    public string Name { get; }

    public string Label { get; }

    /// <summary>The 6 system roles (SRS 2.3), none selected.</summary>
    public static IReadOnlyList<RoleChoice> CreateAll() =>
    [
        new(RoleNames.Researcher, "Researcher"),
        new(RoleNames.PrincipalInvestigator, "Principal Investigator"),
        new(RoleNames.Reviewer, "Reviewer"),
        new(RoleNames.ResearchOffice, "Research Office"),
        new(RoleNames.Committee, "Committee"),
        new(RoleNames.Admin, "Administrator"),
    ];
}
