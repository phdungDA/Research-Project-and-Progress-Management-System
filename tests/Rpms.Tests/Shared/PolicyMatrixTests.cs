using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.Extensions.DependencyInjection;
using Rpms.Api.Authorization;
using Rpms.Domain;

namespace Rpms.Tests.Shared;

/// <summary>
/// The SRS 4.4 permission matrix written out independently of Policies.cs. Columns: RES PI REV RO COM ADM.
/// "Y" = the role may call the function. A row changing in Policies.cs without the SRS changing fails here.
/// </summary>
public class PolicyMatrixTests
{
    private static readonly string[] RoleColumns =
        [Roles.Researcher, Roles.PrincipalInvestigator, Roles.Reviewer, Roles.ResearchOffice, Roles.Committee, Roles.Admin];

    private const string Matrix = """
        CanManageUsers          - - - - - Y
        CanManageOrganisations  - - - Y - Y
        CanViewResearchers      Y Y - Y - Y
        CanManageResearchers    - - - Y - Y
        CanViewCalls            Y Y - Y Y Y
        CanManageCalls          - - - Y - -
        CanViewProposals        Y Y Y Y Y Y
        CanEditProposals        Y Y - - - -
        CanManageProposalAsPi   - Y - - - -
        CanImportProposalXml    - Y - Y - -
        CanExportProposalXml    Y Y - Y - -
        CanAssignReviewers      - - - Y - -
        CanSubmitReviews        - - Y - - -
        CanViewReviews          - Y Y Y Y -
        CanIssueDecisions       - - - - Y -
        CanViewProjects         Y Y - Y Y Y
        CanPlanProject          - Y - - - -
        CanUpdateProgress       Y Y - - - -
        CanDownloadDeliverables Y Y - Y Y Y
        CanVerifyDeliverables   - - - Y - -
        CanViewExpenses         Y Y - Y Y Y
        CanCreateExpense        Y Y - - - -
        CanConfirmExpense       - Y - - - -
        CanApproveExpense       - - - Y - -
        CanEvaluateProject      - - - - Y -
        CanCloseProject         - - - Y - -
        CanViewDashboard        - Y - Y Y Y
        """;

    private static IEnumerable<(string Policy, string Role, bool Allowed)> Cells() =>
        Matrix.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .SelectMany(line =>
            {
                var parts = line.Split(' ', StringSplitOptions.RemoveEmptyEntries);
                return RoleColumns.Select((role, i) => (parts[0], role, parts[i + 1] == "Y"));
            });

    public static TheoryData<string, string, bool> MatrixCells()
    {
        var data = new TheoryData<string, string, bool>();
        foreach (var (policy, role, allowed) in Cells())
        {
            data.Add(policy, role, allowed);
        }

        return data;
    }

    [Fact]
    public void Every_policy_is_in_the_matrix_and_the_other_way_round()
    {
        var inMatrix = Cells().Select(c => c.Policy).Distinct().Order();

        Assert.Equal(inMatrix, Policies.RolesByPolicy.Keys.Order());
    }

    [Theory]
    [MemberData(nameof(MatrixCells))]
    public async Task Policy_allows_exactly_the_roles_of_the_srs_matrix(string policy, string role, bool allowed)
    {
        using var provider = new ServiceCollection()
            .AddLogging()
            .AddAuthorization(options => options.AddRpmsPolicies())
            .BuildServiceProvider();
        var authorization = provider.GetRequiredService<IAuthorizationService>();
        var user = new ClaimsPrincipal(new ClaimsIdentity([new Claim("role", role)], "test", "email", "role"));

        var result = await authorization.AuthorizeAsync(user, resource: null, policy);

        Assert.Equal(allowed, result.Succeeded);
    }

    [Fact]
    public async Task Anonymous_user_is_refused_by_every_policy()
    {
        using var provider = new ServiceCollection()
            .AddLogging()
            .AddAuthorization(options => options.AddRpmsPolicies())
            .BuildServiceProvider();
        var authorization = provider.GetRequiredService<IAuthorizationService>();

        foreach (var policy in Policies.RolesByPolicy.Keys)
        {
            Assert.False((await authorization.AuthorizeAsync(new ClaimsPrincipal(new ClaimsIdentity()), null, policy)).Succeeded, policy);
        }
    }
}
