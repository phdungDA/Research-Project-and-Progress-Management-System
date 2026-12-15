using System.Net.Http.Headers;
using System.Net.Http.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Rpms.Contracts.Auth;
using Rpms.Domain.Calls;
using Rpms.Domain.Enums;
using Rpms.Infrastructure.Persistence;
using Rpms.Infrastructure.Seed;
using Rpms.Tests.Infrastructure;

namespace Rpms.Tests.Seed;

/// <summary>A developer's database that already holds a call with the seeded code.</summary>
public class DbInitializerExistingDataTests(RpmsApiFactory factory) : IClassFixture<RpmsApiFactory>
{
    [Fact]
    public async Task Existing_data_is_left_alone_and_startup_does_not_fail()
    {
        _ = factory.CreateClient();
        await using var scope = factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<RpmsDbContext>();
        db.Calls.Add(new Call
        {
            Code = DbInitializer.CallCode, Title = "Created by hand", FiscalYear = 2026,
            OpenDate = new DateOnly(2026, 1, 1), CloseDate = new DateOnly(2026, 12, 31),
            MaxBudget = 1_000_000_000m, CreatedAt = DateTime.UtcNow,
        });
        await db.SaveChangesAsync();

        await factory.Services.SeedDemoDataAsync(Config(factory.AdminPassword), SeedTestContent.Complete);

        Assert.False(await db.Organisations.AnyAsync());
        Assert.False(await db.Projects.AnyAsync());
    }

    internal static IConfiguration Config(string? password) => new ConfigurationBuilder()
        .AddInMemoryCollection(new Dictionary<string, string?> { [DbInitializer.PasswordKey] = password })
        .Build();
}

/// <summary>The seeded data with the values committed in HandWrittenSeedContent, exactly as the API loads it.</summary>
public class DbInitializerRealContentTests(RpmsApiFactory factory) : IClassFixture<RpmsApiFactory>
{
    private const string ImportUrl = "/api/v1/proposals/import-xml";

    [Fact]
    public async Task Committed_values_load_and_the_valid_XML_sample_can_be_imported()
    {
        var client = factory.CreateClient();

        // Fails here when a hand-written value is out of range, before it can stop anyone's API from starting.
        await factory.Services.SeedDemoDataAsync(DbInitializerExistingDataTests.Config(factory.AdminPassword));
        await CheckDemoDataOfE2E01Async(factory);

        var login = await client.PostAsJsonAsync(
            "/api/v1/auth/login", new LoginRequest("an.nguyen@rpms.edu.vn", factory.AdminPassword));
        var token = (await login.Content.ReadFromJsonAsync<LoginResponse>())!.AccessToken;
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);

        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (!File.Exists(Path.Combine(directory.FullName, "RPMS.slnx")))
        {
            directory = directory.Parent!;
        }

        using var form = new MultipartFormDataContent
        {
            {
                new ByteArrayContent(await File.ReadAllBytesAsync(Path.Combine(directory.FullName, "xml", "proposal_valid_sample.xml"))),
                "file",
                "proposal_valid_sample.xml"
            },
        };
        var response = await client.PostAsync(ImportUrl, form);

        Assert.True(response.IsSuccessStatusCode, await response.Content.ReadAsStringAsync());
    }

    internal static async Task CheckDemoDataOfE2E01Async(RpmsApiFactory factory)
    {
        await using var scope = factory.Services.CreateAsyncScope();
        await CheckAsync(scope.ServiceProvider.GetRequiredService<RpmsDbContext>());
    }

    /// <summary>The expenses named in docs/demo/e2e-01.md: waiting for the office, and approvable (BR-03).</summary>
    private static async Task CheckAsync(RpmsDbContext db)
    {
        // Projects A and B of the document; the other seeded projects appear as the team writes their values.
        string[] demo =
        [
            "Deep learning for quality inspection of printed circuit boards",
            "Low-cost sensor network for campus air quality monitoring",
        ];
        var expenses = db.Expenses.Where(e => demo.Contains(e.Budget!.Project!.Proposal!.Title));
        var pending = await expenses.AsNoTracking()
            .Where(e => e.Status == ExpenseStatus.PendingRo && e.Budget!.Project!.Status == ProjectStatus.Active)
            .OrderBy(e => e.Budget!.Project!.ProjectCode)
            .Select(e => new
            {
                e.Description,
                e.Amount,
                e.Budget!.PlannedAmount,
                Approved = db.Expenses.Where(x => x.BudgetId == e.BudgetId && x.Status == ExpenseStatus.Approved)
                    .Sum(x => (decimal?)x.Amount) ?? 0m,
                OfficeIsMember = e.Budget.Project!.Proposal!.Members
                    .Any(m => m.Researcher!.Email == "office@rpms.edu.vn"),
            })
            .ToListAsync();

        Assert.Equal(
            [("Publication costs, claim 3", 4_588_000m), ("Materials costs, claim 3", 4_500_000m)],
            pending.Select(e => (e.Description, e.Amount)));
        Assert.All(pending, e => Assert.True(!e.OfficeIsMember && e.Approved + e.Amount <= e.PlannedAmount));

        // Budget Utilisation (SRS 8.2) of these two projects, worked out by hand in docs/demo/e2e-01.md.
        Assert.Equal(683_000_000m, await db.Budgets
            .Where(b => demo.Contains(b.Project!.Proposal!.Title)).SumAsync(b => b.PlannedAmount));
        Assert.Equal(34_644_000m, await expenses.Where(e => e.Status == ExpenseStatus.Approved).SumAsync(e => e.Amount));
    }
}

/// <summary>
/// The database once the team has written proposals 3–12 too: the committed values of 1 and 2, and dummy ones for
/// the rest (test data only). The values at the ends of the allowed ranges must load, and the demo data must hold.
/// </summary>
public class DbInitializerFullContentTests(RpmsApiFactory factory) : IClassFixture<RpmsApiFactory>
{
    [Fact]
    public async Task The_other_proposals_load_beside_the_committed_ones_without_changing_the_demo_data()
    {
        _ = factory.CreateClient();
        var proposals = SeedTestContent.Boundary.Proposals.ToDictionary();
        proposals[1] = HandWrittenSeedContent.Value.Proposals[1];
        proposals[2] = HandWrittenSeedContent.Value.Proposals[2];

        await factory.Services.SeedDemoDataAsync(
            DbInitializerExistingDataTests.Config(factory.AdminPassword), new SeedContent(proposals));

        await using var scope = factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<RpmsDbContext>();
        Assert.Equal(9, await db.Projects.CountAsync());
        await DbInitializerRealContentTests.CheckDemoDataOfE2E01Async(factory);
    }
}
