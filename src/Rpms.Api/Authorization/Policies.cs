using Microsoft.AspNetCore.Authorization;
using Rpms.Domain;

namespace Rpms.Api.Authorization;

/// <summary>
/// Role policies, one per row of the SRS 4.4 permission matrix. They answer "may this ROLE call the function";
/// the record-level check ("may this user touch THIS record") is IRecordAccessService, called by the service.
/// ROLE_PI includes every permission of ROLE_RES, so policies open to Researchers list both roles.
/// The Admin appears only in read policies: the Admin performs no business operations.
/// </summary>
public static class Policies
{
    public const string ManageUsers = "CanManageUsers";
    public const string ManageOrganisations = "CanManageOrganisations";
    public const string ViewResearchers = "CanViewResearchers";
    public const string ManageResearchers = "CanManageResearchers";
    public const string ViewCalls = "CanViewCalls";
    public const string ManageCalls = "CanManageCalls";
    public const string ViewProposals = "CanViewProposals";
    public const string EditProposals = "CanEditProposals";
    public const string ManageProposalAsPi = "CanManageProposalAsPi";
    public const string ImportProposalXml = "CanImportProposalXml";
    public const string ExportProposalXml = "CanExportProposalXml";
    public const string AssignReviewers = "CanAssignReviewers";
    public const string SubmitReviews = "CanSubmitReviews";
    public const string ViewReviews = "CanViewReviews";
    public const string IssueDecisions = "CanIssueDecisions";
    public const string ViewProjects = "CanViewProjects";
    public const string PlanProject = "CanPlanProject";
    public const string UpdateProgress = "CanUpdateProgress";
    public const string DownloadDeliverables = "CanDownloadDeliverables";
    public const string VerifyDeliverables = "CanVerifyDeliverables";
    public const string ViewExpenses = "CanViewExpenses";
    public const string CreateExpense = "CanCreateExpense";
    public const string ConfirmExpense = "CanConfirmExpense";
    public const string ApproveExpense = "CanApproveExpense";
    public const string EvaluateProject = "CanEvaluateProject";
    public const string CloseProject = "CanCloseProject";
    public const string ViewDashboard = "CanViewDashboard";

    private const string Res = Roles.Researcher;
    private const string Pi = Roles.PrincipalInvestigator;
    private const string Rev = Roles.Reviewer;
    private const string Ro = Roles.ResearchOffice;
    private const string Com = Roles.Committee;
    private const string Adm = Roles.Admin;

    /// <summary>Roles allowed by each policy (SRS 4.4). Tests compare this table with the matrix.</summary>
    public static IReadOnlyDictionary<string, string[]> RolesByPolicy { get; } = new Dictionary<string, string[]>
    {
        [ManageUsers] = [Adm],
        [ManageOrganisations] = [Ro, Adm],
        [ViewResearchers] = [Res, Pi, Ro, Adm],
        [ManageResearchers] = [Ro, Adm],
        [ViewCalls] = [Res, Pi, Ro, Com, Adm],
        [ManageCalls] = [Ro],
        [ViewProposals] = [Res, Pi, Rev, Ro, Com, Adm],
        [EditProposals] = [Res, Pi],
        [ManageProposalAsPi] = [Pi],
        [ImportProposalXml] = [Pi, Ro],
        [ExportProposalXml] = [Res, Pi, Ro],
        [AssignReviewers] = [Ro],
        [SubmitReviews] = [Rev],
        [ViewReviews] = [Pi, Rev, Ro, Com],
        [IssueDecisions] = [Com],
        [ViewProjects] = [Res, Pi, Ro, Com, Adm],
        [PlanProject] = [Pi],
        [UpdateProgress] = [Res, Pi],
        [DownloadDeliverables] = [Res, Pi, Ro, Com, Adm],
        [VerifyDeliverables] = [Ro],
        [ViewExpenses] = [Res, Pi, Ro, Com, Adm],
        [CreateExpense] = [Res, Pi],
        [ConfirmExpense] = [Pi],
        [ApproveExpense] = [Ro],
        [EvaluateProject] = [Com],
        [CloseProject] = [Ro],
        [ViewDashboard] = [Pi, Ro, Com, Adm],
    };

    public static void AddRpmsPolicies(this AuthorizationOptions options)
    {
        foreach (var (name, roles) in RolesByPolicy)
        {
            options.AddPolicy(name, policy => policy.RequireAuthenticatedUser().RequireRole(roles));
        }
    }
}
