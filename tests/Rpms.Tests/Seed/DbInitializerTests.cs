using System.Net.Http.Headers;
using System.Net.Http.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Rpms.Contracts.Auth;
using Rpms.Domain.Enums;
using Rpms.Domain.Organisations;
using Rpms.Infrastructure.Persistence;
using Rpms.Infrastructure.Seed;
using Rpms.Tests.Infrastructure;

namespace Rpms.Tests.Seed;

public class DbInitializerTests(RpmsApiFactory factory) : IClassFixture<RpmsApiFactory>
{
    /// <summary>Seeding at 07:00 in Vietnam, before the 09:00 the seeded timestamps use.</summary>
    private static readonly DateTime EarlyMorning = DateTime.UtcNow.Date;

    private static IConfiguration Config(string? password) => new ConfigurationBuilder()
        .AddInMemoryCollection(new Dictionary<string, string?> { [DbInitializer.PasswordKey] = password })
        .Build();

    // One test, because the steps depend on each other and share the database.
    [Fact]
    public async Task Seed_data_grows_with_the_written_values_and_matches_the_SRS()
    {
        factory.Clock.Now = new DateTimeOffset(EarlyMorning);
        _ = factory.CreateClient(); // starts the API: migrations and roles
        await using var scope = factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<RpmsDbContext>();
        var password = factory.AdminPassword;
        Task SeedAsync(SeedContent content) => factory.Services.SeedDemoDataAsync(Config(password), content);

        await factory.Services.SeedDemoDataAsync(Config(null), SeedTestContent.Complete);
        Assert.False(await db.Organisations.AnyAsync());

        // Nothing written: everything that needs no review or decision value.
        await SeedAsync(SeedTestContent.Nothing);
        Assert.Equal(5, await db.Organisations.CountAsync());
        Assert.Equal(16, await db.Researchers.CountAsync());
        Assert.Equal(4, await db.Calls.CountAsync());
        Assert.Equal(9, await db.Proposals.CountAsync());
        Assert.False(await db.Projects.AnyAsync());

        // One proposal written: only that one is added.
        await SeedAsync(SeedTestContent.Only(1));
        Assert.Equal(10, await db.Proposals.CountAsync());
        Assert.Equal(1, await db.Projects.CountAsync());

        await SeedAsync(SeedTestContent.Complete);
        await SeedAsync(SeedTestContent.Complete);

        await CheckProposalsAsync(db);
        await CheckProjectsAsync(db);
        await CheckHistoryAsync(db);

        factory.Clock.Now = null;
        await CheckApiAsync(db, password);
    }

    /// <summary>Every seeded record can be read through the API, and every proposal exports XML that passes the XSD.</summary>
    private async Task CheckApiAsync(RpmsDbContext db, string password)
    {
        var client = factory.CreateClient();
        var login = await client.PostAsJsonAsync("/api/v1/auth/login", new LoginRequest("office@rpms.edu.vn", password));
        var token = (await login.Content.ReadFromJsonAsync<LoginResponse>())!.AccessToken;
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);

        async Task GetAsync(string url)
        {
            var response = await client.GetAsync(url);
            Assert.True(response.IsSuccessStatusCode, $"{url}: {await response.Content.ReadAsStringAsync()}");
        }

        foreach (var id in await db.Proposals.Select(p => p.ProposalId).ToListAsync())
        {
            await GetAsync($"/api/v1/proposals/{id}");
            await GetAsync($"/api/v1/proposals/{id}/export-xml");
            await GetAsync($"/api/v1/proposals/{id}/decisions");
        }

        foreach (var id in await db.Projects.Select(p => p.ProjectId).ToListAsync())
        {
            await GetAsync($"/api/v1/projects/{id}");
        }

        foreach (var id in await db.Reviews.Select(r => r.ReviewId).ToListAsync())
        {
            await GetAsync($"/api/v1/reviews/{id}");
        }
    }

    private static async Task CheckProposalsAsync(RpmsDbContext db)
    {
        var proposals = await db.Proposals.AsNoTracking().Include(p => p.Call).Include(p => p.Members)
            .Include(p => p.BudgetItems).ToListAsync();
        Assert.Equal(21, proposals.Count);
        var byStatus = proposals.CountBy(p => p.Status).ToDictionary();
        Assert.Equal(
            (3, 2, 3, 1, 9, 2, 1),
            (byStatus[ProposalStatus.Draft], byStatus[ProposalStatus.Submitted], byStatus[ProposalStatus.UnderReview],
                byStatus[ProposalStatus.RevisionRequired], byStatus[ProposalStatus.Approved],
                byStatus[ProposalStatus.Rejected], byStatus[ProposalStatus.Cancelled]));
        Assert.Equal(6, proposals.Select(p => p.ResearchField).Distinct().Count());
        Assert.All(proposals, p => Assert.Equal(p.RequestedBudget, p.BudgetItems.Sum(i => i.Amount)));
        Assert.All(proposals, p => Assert.True(p.RequestedBudget <= p.Call!.MaxBudget));
        Assert.All(proposals, p => Assert.Single(p.Members, m => m.IsPi));
        var submitted = proposals.Where(p => p.SubmittedAt is not null).Select(p => p.SubmittedAt!.Value).ToList();
        Assert.True(submitted.Max() - submitted.Min() > TimeSpan.FromDays(365));
        Assert.All(proposals.Where(p => p.SubmittedAt is not null && p.RoundNo == 1), p => Assert.InRange(
            DateOnly.FromDateTime(p.SubmittedAt!.Value.AddHours(7)), p.Call!.OpenDate, p.Call.CloseDate));

        var decisions = await db.Decisions.AsNoTracking().ToListAsync();
        var outcomes = decisions.CountBy(d => d.Outcome).ToDictionary();
        Assert.Equal((9, 2, 2), (outcomes[DecisionOutcome.Approved], outcomes[DecisionOutcome.Rejected],
            outcomes[DecisionOutcome.RevisionRequired]));

        var units = await db.Organisations.AsNoTracking().ToDictionaryAsync(o => o.OrgId);
        var reviews = await db.Reviews.AsNoTracking().Include(r => r.Reviewer!.Researcher).ToListAsync();
        Assert.Single(reviews, r => r.Status == ReviewStatus.Declined);
        Assert.Equal(1, await db.CoiDeclarations.CountAsync());
        foreach (var review in reviews) // BR-01
        {
            var proposal = proposals.Single(p => p.ProposalId == review.ProposalId);
            Assert.NotEqual(FacultyRoot.Of(proposal.OrgId, units), FacultyRoot.Of(review.Reviewer!.Researcher!.OrgId, units));
        }

        Assert.All(reviews.Where(r => r.Status != ReviewStatus.Declined).CountBy(r => (r.ProposalId, r.RoundNo)),
            round => Assert.True(round.Value >= 2));
        Assert.All(reviews.Where(r => r.Status == ReviewStatus.Assigned).CountBy(r => r.ReviewerId),
            open => Assert.True(open.Value <= 5));
    }

    private static async Task CheckProjectsAsync(RpmsDbContext db)
    {
        var today = DateOnly.FromDateTime(DateTime.UtcNow.AddHours(7));
        var projects = await db.Projects.AsNoTracking().ToListAsync();
        var byStatus = projects.CountBy(p => p.Status).ToDictionary();
        Assert.Equal((6, 1, 1, 1), (byStatus[ProjectStatus.Active], byStatus[ProjectStatus.Evaluated],
            byStatus[ProjectStatus.Closed], byStatus[ProjectStatus.Cancelled]));
        Assert.All(projects.Where(p => p.Status == ProjectStatus.Active),
            p => Assert.True(p.StartDate < today && today < p.EndDate));
        Assert.Equal(2, await db.FinalEvaluations.CountAsync());

        var milestones = await db.Milestones.AsNoTracking().ToListAsync();
        Assert.True(milestones.Count >= 30);
        Assert.True(milestones.Count(m => m.DueDate < today && m.Status != MilestoneStatus.Completed) >= 5);
        Assert.All(milestones, m =>
        {
            var project = projects.Single(p => p.ProjectId == m.ProjectId);
            Assert.InRange(m.DueDate, project.StartDate, project.EndDate); // BR-04 (4)
        });

        var deliverables = await db.Deliverables.AsNoTracking().ToListAsync();
        Assert.True(deliverables.Count >= 15);
        Assert.Equal(3, deliverables.Select(d => d.Status).Distinct().Count());
        var done = projects.Where(p => p.Status is ProjectStatus.Evaluated or ProjectStatus.Closed)
            .Select(p => p.ProjectId).ToList(); // BR-09
        Assert.DoesNotContain(milestones, m => done.Contains(m.ProjectId) && m.Status != MilestoneStatus.Completed);
        Assert.DoesNotContain(deliverables,
            d => done.Contains(d.ProjectId) && d.IsRequired && d.Status != DeliverableStatus.Verified);

        var budgets = await db.Budgets.AsNoTracking().ToListAsync();
        Assert.Equal(6, budgets.Select(b => b.Category).Distinct().Count());
        foreach (var project in projects) // BR-03 (3)
        {
            var proposalId = project.ProposalId;
            var approved = await db.Decisions
                .Where(d => d.ProposalId == proposalId && d.Outcome == DecisionOutcome.Approved)
                .Select(d => d.ApprovedBudget).SingleAsync();
            Assert.Equal(approved, budgets.Where(b => b.ProjectId == project.ProjectId).Sum(b => b.PlannedAmount));
        }

        var expenses = await db.Expenses.AsNoTracking().Include(e => e.Budget).ToListAsync();
        Assert.True(expenses.Count >= 40);
        Assert.Equal(4, expenses.Select(e => e.Status).Distinct().Count());
        Assert.True(expenses.Max(e => e.ExpenseDate).DayNumber - expenses.Min(e => e.ExpenseDate).DayNumber > 330);
        Assert.All(expenses, e =>
        {
            var project = projects.Single(p => p.ProjectId == e.Budget!.ProjectId);
            Assert.InRange(e.ExpenseDate, project.StartDate, project.EndDate < today ? project.EndDate : today); // BR-04 (5)
            Assert.True(project.Status == ProjectStatus.Active
                        || e.Status is ExpenseStatus.Approved or ExpenseStatus.Rejected);
        });
        Assert.All(budgets, b => Assert.True(expenses
            .Where(e => e.BudgetId == b.BudgetId && e.Status == ExpenseStatus.Approved)
            .Sum(e => e.Amount) <= b.PlannedAmount)); // BR-03 (5)
    }

    /// <summary>The last history row of every workflow record is its status, and nothing is dated in the future.</summary>
    private static async Task CheckHistoryAsync(RpmsDbContext db)
    {
        var rows = await db.WorkflowStatusHistory.AsNoTracking().OrderBy(h => h.HistoryId).ToListAsync();
        Assert.All(rows, h => Assert.True(h.ChangedAt <= EarlyMorning, $"{h.EntityType} {h.EntityId} at {h.ChangedAt:u}"));
        var latest = rows.GroupBy(h => (h.EntityType, h.EntityId)).ToDictionary(g => g.Key, g => g.Last().ToStatus);

        async Task CheckAsync<TStatus>(WorkflowEntityType type, IQueryable<KeyValuePair<int, TStatus>> records)
            where TStatus : struct, Enum
        {
            foreach (var (id, status) in await records.ToListAsync())
            {
                var expected = string.Concat(status.ToString()
                    .Select((c, i) => i > 0 && char.IsUpper(c) ? $"_{c}" : $"{c}")).ToUpperInvariant();
                Assert.Equal((type, id, expected), (type, id, latest[(type, id)]));
            }
        }

        await CheckAsync(WorkflowEntityType.Call, db.Calls.Select(x => new KeyValuePair<int, CallStatus>(x.CallId, x.Status)));
        await CheckAsync(WorkflowEntityType.Proposal,
            db.Proposals.Select(x => new KeyValuePair<int, ProposalStatus>(x.ProposalId, x.Status)));
        await CheckAsync(WorkflowEntityType.Review,
            db.Reviews.Select(x => new KeyValuePair<int, ReviewStatus>(x.ReviewId, x.Status)));
        await CheckAsync(WorkflowEntityType.Project,
            db.Projects.Select(x => new KeyValuePair<int, ProjectStatus>(x.ProjectId, x.Status)));
        await CheckAsync(WorkflowEntityType.Deliverable,
            db.Deliverables.Select(x => new KeyValuePair<int, DeliverableStatus>(x.DeliverableId, x.Status)));
        await CheckAsync(WorkflowEntityType.Expense,
            db.Expenses.Select(x => new KeyValuePair<int, ExpenseStatus>(x.ExpenseId, x.Status)));
    }
}

/// <summary>Dummy values for tests only; the real Seed Data values are written by a team member.</summary>
internal static class SeedTestContent
{
    private static readonly SeedReview Review = new([1m, 1m, 1m], "test", Recommendation.Fund);

    private static SeedRound Round(decimal? budget) => new(Review, Review, new SeedDecision(budget, "test"));

    private static SeedProposalContent Of(int number) => new(
        // 200,000,000 is below every requested budget; proposals 10–12 are not approved.
        Round(number <= 9 ? 200_000_000m : null),
        number == 5 ? Round(null) : null,
        number is 7 or 8 ? new SeedEvaluation(80m, "test") : null);

    public static SeedContent Nothing { get; } = new(new Dictionary<int, SeedProposalContent>());

    public static SeedContent Only(int number) => new(new Dictionary<int, SeedProposalContent> { [number] = Of(number) });

    public static SeedContent Complete { get; } = new(Enumerable.Range(1, 12).ToDictionary(n => n, Of));

    /// <summary>Decimal scores, 0 and the maximum; budgets from the whole request down to a very small one.</summary>
    public static SeedContent Boundary { get; } = new(Enumerable.Range(1, 12).ToDictionary(n => n, AtTheLimits));

    private static SeedProposalContent AtTheLimits(int number)
    {
        decimal[] requested = [450, 300, 420, 360, 240, 270, 390, 310, 220];
        decimal? budget = number > 9 ? null : number % 2 == 0 ? requested[number - 1] * 1_000_000m : 1_000_000m;
        var round = new SeedRound(
            new([0m, 0m, 0m], new string('đ', 2000), Recommendation.Reject),
            new([10m, 9.75m, 5m], "test", Recommendation.Fund),
            new SeedDecision(budget, new string('đ', 2000)));
        return new SeedProposalContent(
            round,
            number == 5 ? round with { Decision = new SeedDecision(null, "test") } : null,
            number is 7 or 8 ? new SeedEvaluation(number == 7 ? 0m : 100m, new string('đ', 2000)) : null);
    }
}
