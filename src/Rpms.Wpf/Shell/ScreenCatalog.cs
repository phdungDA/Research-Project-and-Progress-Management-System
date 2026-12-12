using Rpms.Contracts.Auth;
using Rpms.Wpf.Api;
using Rpms.Wpf.Auth;
using Rpms.Wpf.Calls;
using Rpms.Wpf.Decisions;
using Rpms.Wpf.Execution;
using Rpms.Wpf.Proposals;
using Rpms.Wpf.Reviews;
using Rpms.Wpf.Users;

namespace Rpms.Wpf.Shell;

/// <summary>One menu entry. Module owners replace <see cref="CreateViewModel"/> with their own ViewModel.</summary>
public sealed record ScreenDefinition(
    string Id,
    string Title,
    IReadOnlyList<string> Roles,
    Func<ApiClient, CurrentUserResponse, object> CreateViewModel)
{
    public bool IsVisibleTo(IEnumerable<string> userRoles) => userRoles.Any(Roles.Contains);
}

/// <summary>
/// The 8 screens (SRS 6.1). A screen is shown to every role that has any access to it in the permission
/// matrix (SRS 4.4), read-only roles included. This only tidies the UI; the API enforces the permissions.
/// </summary>
public static class ScreenCatalog
{
    private const string Res = RoleNames.Researcher;
    private const string Pi = RoleNames.PrincipalInvestigator;
    private const string Rev = RoleNames.Reviewer;
    private const string Ro = RoleNames.ResearchOffice;
    private const string Com = RoleNames.Committee;
    private const string Adm = RoleNames.Admin;

    public static IReadOnlyList<ScreenDefinition> All { get; } =
    [
        new("SCR-01", "Account & Users", [Res, Pi, Rev, Ro, Com, Adm], (api, user) => new AccountViewModel(
            user, user.Roles.Contains(Adm) ? new UserAdminViewModel(api, user.UserId) : null)),
        new("SCR-02", "Calls, Criteria & Committee", [Res, Pi, Ro, Com, Adm],
            (api, user) => new CallsViewModel(api, user.Roles.Contains(Ro))),
        new("SCR-03", "Proposals", [Res, Pi, Rev, Ro, Com, Adm],
            (api, user) => new ProposalsViewModel(api, user)),
        new("SCR-04", "Reviewer Assignment & Peer Review", [Ro, Rev],
            (api, user) => new PeerReviewViewModel(api, user)),
        new("SCR-05", "Decisions & Final Evaluation", [Com], (api, _) => new CommitteeViewModel(api)),
        new("SCR-06", "Projects, Milestones & Deliverables", [Res, Pi, Ro, Com, Adm],
            (api, user) => new ProjectsViewModel(api, user)),
        new("SCR-07", "Budget & Expenses", [Res, Pi, Ro, Com, Adm],
            (api, user) => new BudgetExpensesViewModel(api, user)),
        Pending("SCR-08", "Dashboard & Reports", Pi, Ro, Com, Adm),
    ];

    private static ScreenDefinition Pending(string id, string title, params string[] roles) =>
        new(id, title, roles, (_, _) => new PlaceholderViewModel(id, title));
}
