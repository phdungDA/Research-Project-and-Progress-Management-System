using System.Net;
using System.Net.Http.Json;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Rpms.Application.Expenses;
using Rpms.Contracts.Budgets;
using Rpms.Contracts.Common;
using Rpms.Contracts.Expenses;
using Rpms.Domain;
using Rpms.Domain.Enums;
using Rpms.Domain.Expenses;
using Rpms.Domain.Proposals;
using Rpms.Infrastructure.Identity;
using Rpms.Infrastructure.Persistence;
using Rpms.Tests.Infrastructure;
using Rpms.Tests.Milestones;
using Rpms.Tests.Shared;
using static Rpms.Tests.Reviews.ModuleBWorld;

namespace Rpms.Tests.Expenses;

/// <summary>
/// Expenses: SRS 2.2, the 4.4 scope, BR-03 (5), BR-04 (5), BR-10 (3)(5)
/// (TC-13, TC-18, TC-21, TC-28, TC-29 for expenses).
/// </summary>
public class ExpensesEndpointsTests(RpmsApiFactory factory) : IClassFixture<RpmsApiFactory>
{
    private readonly ProjectWorld _projects = new(factory);

    private static string Url(int projectId) => $"/api/v1/projects/{projectId}/expenses";

    private static string Action(int expenseId, string action) => $"/api/v1/expenses/{expenseId}/{action}";

    private static CreateExpenseRequest Claim(int budgetId, decimal amount = 1_000_000m, DateOnly? date = null) =>
        new(budgetId, "Sensor boards", amount, date ?? new DateOnly(2025, 3, 15), "INV-7");

    private static DateOnly VietnamToday() => DateOnly.FromDateTime(DateTime.UtcNow.AddHours(7));

    private Task<Account> OfficeAsync() => _projects.World.AccountAsync(Roles.ResearchOffice);

    private Task<Expense> FindAsync(int expenseId) =>
        _projects.World.DbAsync(db => db.Expenses.AsNoTracking().SingleAsync(e => e.ExpenseId == expenseId));

    private Task<int> CountAsync(int projectId) =>
        _projects.World.DbAsync(db => db.Expenses.CountAsync(e => e.Budget!.ProjectId == projectId));

    private Task<List<string>> HistoryAsync(int expenseId) =>
        _projects.World.HistoryAsync(WorkflowEntityType.Expense, expenseId);

    private static async Task<ExpenseResponse> CreateAsync(Account account, int projectId, CreateExpenseRequest request) =>
        await ReadAsync<ExpenseResponse>(
            await account.Client.PostAsJsonAsync(Url(projectId), request), HttpStatusCode.Created);

    private static Task<HttpResponseMessage> PatchAsync(Account account, int expenseId, string action) =>
        account.Client.PatchAsync(Action(expenseId, action), null);

    private static Task<HttpResponseMessage> RejectAsync(Account account, int expenseId, string reason = "No invoice") =>
        account.Client.PatchAsJsonAsync(Action(expenseId, "reject"), new RejectExpenseRequest(reason));

    // ---- create ----

    [Fact]
    public async Task A_members_expense_waits_for_the_pi_and_the_pis_own_goes_to_the_office()
    {
        var s = await _projects.ProjectAsync();

        var response = await s.Member.Client.PostAsJsonAsync(Url(s.ProjectId), Claim(s.PersonnelId));
        var byMember = await ReadAsync<ExpenseResponse>(response, HttpStatusCode.Created);
        var byPi = await CreateAsync(s.Pi, s.ProjectId, Claim(s.EquipmentId));

        Assert.Equal($"/api/v1/expenses/{byMember.ExpenseId}", response.Headers.Location!.ToString());
        Assert.Equal(("PENDING_PI", "PERSONNEL", s.Member.UserId), (byMember.Status, byMember.Category, byMember.CreatedBy));
        Assert.NotNull(byMember.CreatedByName);
        Assert.Equal("PENDING_RO", byPi.Status);
        Assert.Null(byPi.PiConfirmedAt);
        Assert.Equal(["PENDING_PI"], await HistoryAsync(byMember.ExpenseId));
        Assert.Equal(["PENDING_RO"], await HistoryAsync(byPi.ExpenseId));
    }

    [Fact]
    public async Task Only_project_members_create_expenses()
    {
        var s = await _projects.ProjectAsync();
        var other = await _projects.ProjectAsync();

        await AssertProblemAsync(await other.Pi.Client.PostAsJsonAsync(Url(s.ProjectId), Claim(s.PersonnelId)),
            HttpStatusCode.Forbidden, ErrorCodes.ForbiddenResource);
        var office = await OfficeAsync();
        Assert.Equal(HttpStatusCode.Forbidden,
            (await office.Client.PostAsJsonAsync(Url(s.ProjectId), Claim(s.PersonnelId))).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden,
            (await s.Committee.Client.PostAsJsonAsync(Url(s.ProjectId), Claim(s.PersonnelId))).StatusCode);
        await AssertProblemAsync(await s.Pi.Client.PostAsJsonAsync(Url(999_999), Claim(s.PersonnelId)),
            HttpStatusCode.NotFound, ErrorCodes.NotFound);
        Assert.Equal(0, await CountAsync(s.ProjectId));
    }

    [Fact]
    public async Task Malformed_data_or_a_line_of_another_project_is_400()
    {
        var s = await _projects.ProjectAsync();
        var other = await _projects.ProjectAsync();
        Task<HttpResponseMessage> Post(CreateExpenseRequest request) =>
            s.Pi.Client.PostAsJsonAsync(Url(s.ProjectId), request);

        await AssertValidationAsync(await Post(Claim(other.PersonnelId)), "budgetId");
        await AssertValidationAsync(await Post(Claim(s.PersonnelId, 0)), "amount");
        await AssertValidationAsync(await Post(Claim(s.PersonnelId, 1.001m)), "amount");
        await AssertValidationAsync(await Post(Claim(s.PersonnelId) with { Description = " " }), "description");
        await AssertValidationAsync(
            await Post(Claim(s.PersonnelId) with { InvoiceRef = new string('x', 101) }), "invoiceRef");
        Assert.Equal(0, await CountAsync(s.ProjectId));
    }

    [Fact]
    public async Task Expense_date_outside_the_project_or_after_today_is_422() // TC-28, BR-04 (5)
    {
        var s = await _projects.ProjectAsync();
        Task<HttpResponseMessage> Post(DateOnly date) =>
            s.Pi.Client.PostAsJsonAsync(Url(s.ProjectId), Claim(s.PersonnelId, date: date));

        await AssertProblemAsync(await Post(ProjectWorld.StartDate.AddDays(-1)),
            HttpStatusCode.UnprocessableEntity, ErrorCodes.InvalidDateRange);
        await AssertProblemAsync(await Post(VietnamToday().AddDays(1)),
            HttpStatusCode.UnprocessableEntity, ErrorCodes.InvalidDateRange);
        Assert.Equal(HttpStatusCode.Created, (await Post(ProjectWorld.StartDate)).StatusCode);
        Assert.Equal(HttpStatusCode.Created, (await Post(VietnamToday())).StatusCode);

        var endDate = new DateOnly(2025, 6, 30);
        await _projects.World.DbAsync(db => db.Projects.Where(p => p.ProjectId == s.ProjectId)
            .ExecuteUpdateAsync(u => u.SetProperty(p => p.EndDate, endDate)));
        await AssertProblemAsync(await Post(endDate.AddDays(1)),
            HttpStatusCode.UnprocessableEntity, ErrorCodes.InvalidDateRange);
        Assert.Equal(HttpStatusCode.Created, (await Post(endDate)).StatusCode);
    }

    [Theory] // BR-10 (3); TC-29 for expenses
    [InlineData(ProjectStatus.Cancelled)]
    [InlineData(ProjectStatus.Evaluated)]
    [InlineData(ProjectStatus.Closed)]
    public async Task Every_expense_write_needs_an_active_project(ProjectStatus status)
    {
        var s = await _projects.ProjectAsync(status);
        var office = await OfficeAsync();
        await _projects.ExpenseAsync(s.PersonnelId, s.Member.UserId, 1_000m, ExpenseStatus.PendingPi);
        await _projects.ExpenseAsync(s.PersonnelId, s.Member.UserId, 2_000m, ExpenseStatus.PendingRo);
        var ids = await _projects.World.DbAsync(db => db.Expenses.Where(e => e.Budget!.ProjectId == s.ProjectId)
            .OrderBy(e => e.Amount).Select(e => e.ExpenseId).ToListAsync());

        foreach (var response in new[]
        {
            await s.Pi.Client.PostAsJsonAsync(Url(s.ProjectId), Claim(s.PersonnelId)),
            await PatchAsync(s.Pi, ids[0], "confirm"),
            await PatchAsync(office, ids[1], "approve"),
            await RejectAsync(s.Pi, ids[0]),
            await RejectAsync(office, ids[1]),
        })
        {
            await AssertProblemAsync(response, HttpStatusCode.Conflict, ErrorCodes.InvalidStateTransition);
        }

        Assert.Equal(2, await CountAsync(s.ProjectId));
        Assert.Equal(ExpenseStatus.PendingPi, (await FindAsync(ids[0])).Status);
        Assert.Equal(ExpenseStatus.PendingRo, (await FindAsync(ids[1])).Status);
    }

    // ---- confirm and approve ----

    [Fact]
    public async Task Pi_confirms_and_the_office_approves()
    {
        var s = await _projects.ProjectAsync();
        var office = await OfficeAsync();
        var created = await CreateAsync(s.Member, s.ProjectId, Claim(s.PersonnelId, 10_000_000m));

        var confirmed = await ReadAsync<ExpenseResponse>(await PatchAsync(s.Pi, created.ExpenseId, "confirm"));
        var approved = await ReadAsync<ExpenseResponse>(await PatchAsync(office, created.ExpenseId, "approve"));

        Assert.Equal("PENDING_RO", confirmed.Status);
        Assert.NotNull(confirmed.PiConfirmedAt);
        Assert.Equal(("APPROVED", office.UserId), (approved.Status, approved.ApprovedBy));
        Assert.NotNull(approved.ApprovedAt);
        Assert.Equal(["PENDING_PI", "PENDING_RO", "APPROVED"], await HistoryAsync(created.ExpenseId));
        var budget = await ReadAsync<ProjectBudgetResponse>(
            await s.Pi.Client.GetAsync($"/api/v1/projects/{s.ProjectId}/budgets"));
        Assert.Equal(10_000_000m, budget.SpentTotal);
    }

    [Fact]
    public async Task Confirm_and_approve_follow_the_status_and_the_role()
    {
        var s = await _projects.ProjectAsync();
        var other = await _projects.ProjectAsync();
        var office = await OfficeAsync();
        var id = (await CreateAsync(s.Member, s.ProjectId, Claim(s.PersonnelId))).ExpenseId;

        Assert.Equal(HttpStatusCode.Forbidden, (await PatchAsync(s.Member, id, "confirm")).StatusCode);
        await AssertProblemAsync(await PatchAsync(other.Pi, id, "confirm"),
            HttpStatusCode.Forbidden, ErrorCodes.NotProjectPi);
        await AssertProblemAsync(await PatchAsync(office, id, "approve"), // still waiting for the PI
            HttpStatusCode.Conflict, ErrorCodes.InvalidStateTransition);
        Assert.Equal(HttpStatusCode.OK, (await PatchAsync(s.Pi, id, "confirm")).StatusCode);
        await AssertProblemAsync(await PatchAsync(s.Pi, id, "confirm"),
            HttpStatusCode.Conflict, ErrorCodes.InvalidStateTransition);
        Assert.Equal(HttpStatusCode.Forbidden, (await PatchAsync(s.Pi, id, "approve")).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await PatchAsync(office, id, "approve")).StatusCode);
        await AssertProblemAsync(await PatchAsync(office, id, "approve"),
            HttpStatusCode.Conflict, ErrorCodes.InvalidStateTransition);
        await AssertProblemAsync(await PatchAsync(office, 999_999, "approve"),
            HttpStatusCode.NotFound, ErrorCodes.NotFound);
    }

    [Fact]
    public async Task Approving_above_the_budget_line_is_422() // TC-13, BR-03 (5)
    {
        var s = await _projects.ProjectAsync();
        var office = await OfficeAsync();
        await _projects.ExpenseAsync(s.PersonnelId, s.Pi.UserId, 50_000_000m, ExpenseStatus.Approved);
        var tooMuch = await CreateAsync(s.Pi, s.ProjectId, Claim(s.PersonnelId, 10_000_000.01m));
        var rest = await CreateAsync(s.Pi, s.ProjectId, Claim(s.PersonnelId, 10_000_000m));

        await AssertProblemAsync(await PatchAsync(office, tooMuch.ExpenseId, "approve"),
            HttpStatusCode.UnprocessableEntity, ErrorCodes.BudgetExceeded);

        Assert.Equal(ExpenseStatus.PendingRo, (await FindAsync(tooMuch.ExpenseId)).Status);
        Assert.Equal(["PENDING_RO"], await HistoryAsync(tooMuch.ExpenseId));
        Assert.Equal(HttpStatusCode.OK, (await PatchAsync(office, rest.ExpenseId, "approve")).StatusCode);
    }

    [Fact]
    public async Task Two_approvals_at_the_same_time_cannot_overspend_a_line()
    {
        var s = await _projects.ProjectAsync();
        var office = await OfficeAsync();
        var first = await CreateAsync(s.Pi, s.ProjectId, Claim(s.PersonnelId, 40_000_000m));
        var second = await CreateAsync(s.Pi, s.ProjectId, Claim(s.PersonnelId, 40_000_000m));

        var responses = await Task.WhenAll(
            PatchAsync(office, first.ExpenseId, "approve"), PatchAsync(office, second.ExpenseId, "approve"));

        Assert.Equal([HttpStatusCode.OK, HttpStatusCode.UnprocessableEntity], responses.Select(r => r.StatusCode).Order());
    }

    [Fact]
    public async Task Office_member_of_the_project_cannot_approve_or_reject() // TC-21
    {
        var s = await _projects.ProjectAsync();
        var faculty = await _projects.World.UnitAsync();
        var office = await _projects.World.AccountAsync(Roles.ResearchOffice, faculty);
        await _projects.World.DbAsync(async db =>
        {
            var proposalId = await db.Projects.Where(p => p.ProjectId == s.ProjectId).Select(p => p.ProposalId).SingleAsync();
            db.ProposalMembers.Add(new ProposalMember { ProposalId = proposalId, ResearcherId = office.ResearcherId });
            return await db.SaveChangesAsync();
        });
        var id = (await CreateAsync(s.Pi, s.ProjectId, Claim(s.PersonnelId))).ExpenseId;

        await AssertProblemAsync(await PatchAsync(office, id, "approve"),
            HttpStatusCode.Forbidden, ErrorCodes.ForbiddenResource);
        await AssertProblemAsync(await RejectAsync(office, id),
            HttpStatusCode.Forbidden, ErrorCodes.ForbiddenResource);
        Assert.Equal(ExpenseStatus.PendingRo, (await FindAsync(id)).Status);
    }

    [Fact]
    public async Task A_write_between_the_read_and_the_save_is_409() // BR-10 (5), rowversion
    {
        var s = await _projects.ProjectAsync();
        var office = await OfficeAsync();
        var id = (await CreateAsync(s.Pi, s.ProjectId, Claim(s.PersonnelId))).ExpenseId;

        // Same database and signing key, plus an interceptor that touches the expense just before it is saved.
        var signingKey = factory.Services.GetRequiredService<IConfiguration>()["Jwt:SigningKey"];
        await using var racing = factory.WithWebHostBuilder(builder =>
        {
            builder.UseSetting("Jwt:SigningKey", signingKey);
            builder.ConfigureTestServices(services => services.ConfigureDbContext<RpmsDbContext>(
                options => options.AddInterceptors(new TouchExpenseBeforeSave())));
        });
        var client = racing.CreateClient();
        client.DefaultRequestHeaders.Authorization = office.Client.DefaultRequestHeaders.Authorization;

        await AssertProblemAsync(await client.PatchAsync(Action(id, "approve"), null),
            HttpStatusCode.Conflict, ErrorCodes.ConcurrencyConflict);

        Assert.Equal(ExpenseStatus.PendingRo, (await FindAsync(id)).Status);
        Assert.Equal(["PENDING_RO"], await HistoryAsync(id));
    }

    [Fact]
    public async Task Nothing_is_kept_when_the_history_cannot_be_written()
    {
        var s = await _projects.ProjectAsync();
        var office = await OfficeAsync();
        var id = (await CreateAsync(s.Pi, s.ProjectId, Claim(s.PersonnelId))).ExpenseId;

        var create = await factory.WhileFailingAsync("Workflow_Status_History", "[to_status] <> 'PENDING_PI'",
            () => s.Member.Client.PostAsJsonAsync(Url(s.ProjectId), Claim(s.PersonnelId)));
        var approve = await factory.WhileFailingAsync("Workflow_Status_History", "[to_status] <> 'APPROVED'",
            () => PatchAsync(office, id, "approve"));

        Assert.Equal(HttpStatusCode.InternalServerError, create.StatusCode);
        Assert.Equal(HttpStatusCode.InternalServerError, approve.StatusCode);
        Assert.Equal(1, await CountAsync(s.ProjectId));
        Assert.Equal(ExpenseStatus.PendingRo, (await FindAsync(id)).Status);
    }

    // ---- reject ----

    [Fact]
    public async Task Pi_rejects_at_pending_pi_and_the_office_at_pending_ro()
    {
        var s = await _projects.ProjectAsync();
        var office = await OfficeAsync();
        var atPi = (await CreateAsync(s.Member, s.ProjectId, Claim(s.PersonnelId))).ExpenseId;
        var atOffice = (await CreateAsync(s.Pi, s.ProjectId, Claim(s.PersonnelId))).ExpenseId;

        await AssertProblemAsync(await RejectAsync(office, atPi),
            HttpStatusCode.Forbidden, ErrorCodes.NotProjectPi);
        await AssertProblemAsync(await RejectAsync(s.Pi, atOffice),
            HttpStatusCode.Forbidden, ErrorCodes.ForbiddenResource);
        Assert.Equal(HttpStatusCode.Forbidden, (await RejectAsync(s.Member, atPi)).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await RejectAsync(s.Committee, atOffice)).StatusCode);
        await AssertValidationAsync(await RejectAsync(s.Pi, atPi, " "), "reason");

        var byPi = await ReadAsync<ExpenseResponse>(await RejectAsync(s.Pi, atPi, " Not in the plan "));
        var byOffice = await ReadAsync<ExpenseResponse>(await RejectAsync(office, atOffice));

        Assert.Equal(("REJECTED", "Not in the plan"), (byPi.Status, byPi.RejectReason));
        Assert.Equal(("REJECTED", "No invoice"), (byOffice.Status, byOffice.RejectReason));
        Assert.Equal(["PENDING_PI", "REJECTED"], await HistoryAsync(atPi));
        await AssertProblemAsync(await RejectAsync(office, atOffice),
            HttpStatusCode.Conflict, ErrorCodes.InvalidStateTransition);
    }

    [Fact]
    public async Task Pending_expenses_of_a_cancelled_project_are_rejected_for_module_b()
    {
        var s = await _projects.ProjectAsync();
        await _projects.ExpenseAsync(s.PersonnelId, s.Member.UserId, 1m, ExpenseStatus.PendingPi);
        await _projects.ExpenseAsync(s.PersonnelId, s.Pi.UserId, 2m, ExpenseStatus.PendingRo);
        await _projects.ExpenseAsync(s.EquipmentId, s.Pi.UserId, 3m, ExpenseStatus.Approved);
        var office = await OfficeAsync();

        await _projects.World.DbAsync(async db =>
        {
            var user = new FakeCurrentUser(office.UserId, Roles.ResearchOffice);
            var service = new ExpenseService(
                db, user, new RecordAccessService(db, user), new StatusHistoryService(db, user, TimeProvider.System),
                TimeProvider.System);
            await service.RejectPendingExpensesAsync(s.ProjectId, "Funding withdrawn", CancellationToken.None);
            return await db.SaveChangesAsync(); // the caller saves, in its own transaction
        });

        var expenses = await _projects.World.DbAsync(db => db.Expenses.AsNoTracking()
            .Where(e => e.Budget!.ProjectId == s.ProjectId).OrderBy(e => e.Amount).ToListAsync());
        Assert.Equal([ExpenseStatus.Rejected, ExpenseStatus.Rejected, ExpenseStatus.Approved], expenses.Select(e => e.Status));
        Assert.Equal(["Funding withdrawn", "Funding withdrawn", null], expenses.Select(e => e.RejectReason));
        Assert.Equal(["REJECTED"], await HistoryAsync(expenses[0].ExpenseId));
        Assert.Empty(await HistoryAsync(expenses[2].ExpenseId));
    }

    // ---- list ----

    [Fact]
    public async Task List_follows_the_scope_of_the_matrix() // TC-18
    {
        var s = await _projects.ProjectAsync();
        var other = await _projects.ProjectAsync();
        var office = await OfficeAsync();
        var admin = await _projects.World.AccountAsync(Roles.Admin);
        var reviewer = await _projects.World.ReviewerAsync(await _projects.World.UnitAsync());

        foreach (var account in new[] { s.Pi, s.Member, s.Committee, office, admin })
        {
            Assert.Equal(HttpStatusCode.OK, (await account.Client.GetAsync(Url(s.ProjectId))).StatusCode);
        }

        Assert.Equal(HttpStatusCode.Forbidden, (await reviewer.Client.GetAsync(Url(s.ProjectId))).StatusCode);
        foreach (var account in new[] { other.Pi, other.Member, other.Committee })
        {
            await AssertProblemAsync(await account.Client.GetAsync(Url(s.ProjectId)),
                HttpStatusCode.Forbidden, ErrorCodes.ForbiddenResource);
        }

        await AssertProblemAsync(await office.Client.GetAsync(Url(999_999)), HttpStatusCode.NotFound, ErrorCodes.NotFound);
        Assert.Equal(HttpStatusCode.Unauthorized, (await factory.CreateClient().GetAsync(Url(s.ProjectId))).StatusCode);
    }

    [Fact]
    public async Task List_filters_sorts_and_pages()
    {
        var s = await _projects.ProjectAsync();
        await CreateAsync(s.Pi, s.ProjectId, new(s.PersonnelId, "Assistant salary", 3_000m, new DateOnly(2025, 1, 10), "HR-1"));
        await CreateAsync(s.Pi, s.ProjectId, new(s.EquipmentId, "Camera", 2_000m, new DateOnly(2025, 2, 10), "INV-CAM"));
        await CreateAsync(s.Member, s.ProjectId, new(s.EquipmentId, "Cables", 1_000m, new DateOnly(2025, 3, 10), null));

        async Task<List<string>> NamesAsync(string query) =>
            (await ReadAsync<PagedResult<ExpenseResponse>>(await s.Pi.Client.GetAsync($"{Url(s.ProjectId)}{query}")))
            .Items.Select(e => e.Description).ToList();

        Assert.Equal(["Assistant salary", "Camera", "Cables"], await NamesAsync(""));
        Assert.Equal(["Cables", "Camera", "Assistant salary"], await NamesAsync("?sortBy=amount"));
        Assert.Equal(["Camera", "Cables"], await NamesAsync("?category=equipment"));
        Assert.Equal(["Cables"], await NamesAsync("?status=PENDING_PI"));
        Assert.Equal(["Camera"], await NamesAsync("?from=2025-02-01&to=2025-02-28"));
        Assert.Equal(["Camera"], await NamesAsync("?search=INV-CAM"));

        var page = await ReadAsync<PagedResult<ExpenseResponse>>(
            await s.Pi.Client.GetAsync($"{Url(s.ProjectId)}?page=2&pageSize=2"));
        Assert.Equal((3, 2, "Cables"), (page.TotalCount, page.TotalPages, Assert.Single(page.Items).Description));

        await AssertValidationAsync(await s.Pi.Client.GetAsync($"{Url(s.ProjectId)}?status=PAID"), "status");
        await AssertValidationAsync(await s.Pi.Client.GetAsync($"{Url(s.ProjectId)}?sortBy=createdBy"), "sortBy");
        await AssertValidationAsync(
            await s.Pi.Client.GetAsync($"{Url(s.ProjectId)}?from=2025-03-01&to=2025-02-01"), "to");
    }

    /// <summary>Stands for another request that changes the expense after this one has read it.</summary>
    private sealed class TouchExpenseBeforeSave : SaveChangesInterceptor
    {
        public override async ValueTask<InterceptionResult<int>> SavingChangesAsync(
            DbContextEventData eventData, InterceptionResult<int> result, CancellationToken cancellationToken = default)
        {
            var db = eventData.Context!;
            foreach (var entry in db.ChangeTracker.Entries<Expense>().Where(e => e.State == EntityState.Modified).ToList())
            {
                var id = entry.Entity.ExpenseId;
                await db.Database.ExecuteSqlAsync(
                    $"UPDATE [Expense] SET [description] = [description] WHERE [expense_id] = {id}", cancellationToken);
            }

            return result;
        }
    }
}
