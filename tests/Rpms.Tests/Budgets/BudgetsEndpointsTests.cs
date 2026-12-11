using System.Net;
using System.Net.Http.Json;
using Rpms.Contracts.Budgets;
using Rpms.Domain;
using Rpms.Domain.Enums;
using Rpms.Tests.Infrastructure;
using Rpms.Tests.Milestones;
using static Rpms.Tests.Reviews.ModuleBWorld;

namespace Rpms.Tests.Budgets;

/// <summary>Budgets: BR-03 (4), BR-10 (3) and the 4.4 scope (TC-27).</summary>
public class BudgetsEndpointsTests(RpmsApiFactory factory) : IClassFixture<RpmsApiFactory>
{
    private readonly ProjectWorld _projects = new(factory);

    private static string Url(int projectId) => $"/api/v1/projects/{projectId}/budgets";

    private static UpdateBudgetsRequest Lines(params (string Category, decimal Amount)[] lines) =>
        new(lines.Select(l => new BudgetLineRequest(l.Category, l.Amount)).ToList());

    private static async Task<List<(string, decimal)>> PlannedAsync(HttpClient client, int projectId)
    {
        var budget = await ReadAsync<ProjectBudgetResponse>(await client.GetAsync(Url(projectId)));
        return budget.Lines.Select(l => (l.Category, l.PlannedAmount)).ToList();
    }

    [Fact]
    public async Task Get_returns_the_lines_with_the_approved_spending_only()
    {
        var s = await _projects.ProjectAsync();
        await _projects.ExpenseAsync(s.PersonnelId, s.Pi.UserId, 10_000_000m, ExpenseStatus.Approved);
        await _projects.ExpenseAsync(s.PersonnelId, s.Pi.UserId, 5_000_000m, ExpenseStatus.Approved);
        await _projects.ExpenseAsync(s.PersonnelId, s.Pi.UserId, 7_000_000m, ExpenseStatus.PendingRo);
        await _projects.ExpenseAsync(s.EquipmentId, s.Pi.UserId, 8_000_000m, ExpenseStatus.Rejected);

        var budget = await ReadAsync<ProjectBudgetResponse>(await s.Member.Client.GetAsync(Url(s.ProjectId)));

        Assert.Equal((ProjectWorld.ApprovedBudget, 90_000_000m, 15_000_000m),
            (budget.ApprovedBudget, budget.PlannedTotal, budget.SpentTotal));
        Assert.Equal(
            [("PERSONNEL", 60_000_000m, 15_000_000m, 45_000_000m), ("EQUIPMENT", 30_000_000m, 0m, 30_000_000m)],
            budget.Lines.Select(l => (l.Category, l.PlannedAmount, l.SpentAmount, l.RemainingAmount)));
    }

    [Fact]
    public async Task Pi_reallocates_up_to_the_approved_budget_and_replaces_the_lines()
    {
        var s = await _projects.ProjectAsync();

        var budget = await ReadAsync<ProjectBudgetResponse>(await s.Pi.Client.PutAsJsonAsync(
            Url(s.ProjectId), Lines(("PERSONNEL", 80_000_000m), ("travel", 20_000_000m))));

        Assert.Equal(ProjectWorld.ApprovedBudget, budget.PlannedTotal);
        Assert.Equal([("PERSONNEL", 80_000_000m), ("TRAVEL", 20_000_000m)], await PlannedAsync(s.Pi.Client, s.ProjectId));
        Assert.Equal(s.PersonnelId, budget.Lines[0].BudgetId); // kept, so its expenses stay attached
    }

    [Fact]
    public async Task Total_above_the_approved_budget_is_422() // BR-03 (4)
    {
        var s = await _projects.ProjectAsync();

        await AssertProblemAsync(
            await s.Pi.Client.PutAsJsonAsync(Url(s.ProjectId),
                Lines(("PERSONNEL", 70_000_000m), ("EQUIPMENT", 30_000_000.01m))),
            HttpStatusCode.UnprocessableEntity, ErrorCodes.BudgetExceeded);

        Assert.Equal([("PERSONNEL", 60_000_000m), ("EQUIPMENT", 30_000_000m)], await PlannedAsync(s.Pi.Client, s.ProjectId));
    }

    [Fact]
    public async Task A_line_cannot_go_below_its_approved_spending() // TC-27
    {
        var s = await _projects.ProjectAsync();
        await _projects.ExpenseAsync(s.PersonnelId, s.Pi.UserId, 25_000_000m, ExpenseStatus.Approved);

        await AssertProblemAsync(
            await s.Pi.Client.PutAsJsonAsync(Url(s.ProjectId),
                Lines(("PERSONNEL", 24_999_999m), ("EQUIPMENT", 30_000_000m))),
            HttpStatusCode.UnprocessableEntity, ErrorCodes.BudgetBelowSpent);
        await AssertProblemAsync( // leaving the line out allocates nothing to it
            await s.Pi.Client.PutAsJsonAsync(Url(s.ProjectId), Lines(("EQUIPMENT", 30_000_000m))),
            HttpStatusCode.UnprocessableEntity, ErrorCodes.BudgetBelowSpent);
        Assert.Equal([("PERSONNEL", 60_000_000m), ("EQUIPMENT", 30_000_000m)], await PlannedAsync(s.Pi.Client, s.ProjectId));

        var response = await s.Pi.Client.PutAsJsonAsync(
            Url(s.ProjectId), Lines(("PERSONNEL", 25_000_000m), ("EQUIPMENT", 30_000_000m)));
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }

    [Fact]
    public async Task A_line_with_unapproved_expenses_stays_with_nothing_allocated()
    {
        var s = await _projects.ProjectAsync();
        await _projects.ExpenseAsync(s.PersonnelId, s.Pi.UserId, 5_000_000m, ExpenseStatus.PendingPi);

        var response = await s.Pi.Client.PutAsJsonAsync(Url(s.ProjectId), Lines(("OTHER", 1_000_000m)));

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal([("PERSONNEL", 0m), ("OTHER", 1_000_000m)], await PlannedAsync(s.Pi.Client, s.ProjectId));
    }

    [Fact]
    public async Task Malformed_data_is_400()
    {
        var s = await _projects.ProjectAsync();
        Task<HttpResponseMessage> Put(UpdateBudgetsRequest request) => s.Pi.Client.PutAsJsonAsync(Url(s.ProjectId), request);

        await AssertValidationAsync(await Put(Lines()), "lines");
        await AssertValidationAsync(await Put(Lines(("FOOD", 1m))), "lines");
        await AssertValidationAsync(await Put(Lines(("TRAVEL", 1m), ("travel", 2m))), "lines");
        await AssertValidationAsync(await Put(Lines(("TRA_VEL", 1m))), "lines");
        await AssertValidationAsync(await Put(Lines(("TRAVEL", 1m), (" travel ", 2m))), "lines");
        await AssertValidationAsync(await Put(Lines(("TRAVEL", -1m))), "lines[0].plannedAmount");
        await AssertValidationAsync(await Put(Lines(("TRAVEL", 1.001m))), "lines[0].plannedAmount");
    }

    [Theory] // BR-10 (3)
    [InlineData(ProjectStatus.Cancelled)]
    [InlineData(ProjectStatus.Evaluated)]
    [InlineData(ProjectStatus.Closed)]
    public async Task Budget_is_locked_unless_the_project_is_active(ProjectStatus status)
    {
        var s = await _projects.ProjectAsync(status);

        await AssertProblemAsync(
            await s.Pi.Client.PutAsJsonAsync(Url(s.ProjectId), Lines(("PERSONNEL", 1m))),
            HttpStatusCode.Conflict, ErrorCodes.InvalidStateTransition);

        Assert.Equal([("PERSONNEL", 60_000_000m), ("EQUIPMENT", 30_000_000m)], await PlannedAsync(s.Pi.Client, s.ProjectId));
    }

    [Fact]
    public async Task Only_the_roles_and_records_of_the_matrix_are_allowed() // SRS 4.4
    {
        var s = await _projects.ProjectAsync();
        var other = await _projects.ProjectAsync();
        var office = await _projects.World.AccountAsync(Roles.ResearchOffice);
        var reviewer = await _projects.World.ReviewerAsync(await _projects.World.UnitAsync());
        var admin = await _projects.World.SignInAsync(factory.AdminEmail, factory.AdminPassword);
        var request = Lines(("PERSONNEL", 1m));

        foreach (var client in new[] { s.Pi.Client, s.Member.Client, s.Committee.Client, office.Client, admin })
        {
            Assert.Equal(HttpStatusCode.OK, (await client.GetAsync(Url(s.ProjectId))).StatusCode);
        }

        await AssertProblemAsync(await other.Member.Client.GetAsync(Url(s.ProjectId)),
            HttpStatusCode.Forbidden, ErrorCodes.ForbiddenResource);
        await AssertProblemAsync(await other.Committee.Client.GetAsync(Url(s.ProjectId)),
            HttpStatusCode.Forbidden, ErrorCodes.ForbiddenResource);
        Assert.Equal(HttpStatusCode.Forbidden, (await reviewer.Client.GetAsync(Url(s.ProjectId))).StatusCode);

        await AssertProblemAsync(await other.Pi.Client.PutAsJsonAsync(Url(s.ProjectId), request),
            HttpStatusCode.Forbidden, ErrorCodes.NotProjectPi);
        foreach (var client in new[] { s.Member.Client, s.Committee.Client, office.Client, admin })
        {
            Assert.Equal(HttpStatusCode.Forbidden, (await client.PutAsJsonAsync(Url(s.ProjectId), request)).StatusCode);
        }

        Assert.Equal(HttpStatusCode.Unauthorized, (await factory.CreateClient().GetAsync(Url(s.ProjectId))).StatusCode);
    }

    [Fact]
    public async Task Unknown_project_is_404()
    {
        var s = await _projects.ProjectAsync();

        await AssertProblemAsync(await s.Pi.Client.GetAsync(Url(int.MaxValue)), HttpStatusCode.NotFound, ErrorCodes.NotFound);
        await AssertProblemAsync(await s.Pi.Client.PutAsJsonAsync(Url(int.MaxValue), Lines(("OTHER", 1m))),
            HttpStatusCode.NotFound, ErrorCodes.NotFound);
    }
}
