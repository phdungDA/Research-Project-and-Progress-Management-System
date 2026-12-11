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
    private static readonly SeedContent Unwritten = new(
        new SeedProjectContent(new(null, null, null), new(null, null, null), new(null, null)),
        new SeedProjectContent(new(null, null, null), new(null, null, null), new(null, null)));

    private static IConfiguration Config(string? password) => new ConfigurationBuilder()
        .AddInMemoryCollection(new Dictionary<string, string?> { [DbInitializer.PasswordKey] = password })
        .Build();

    // One test, because the steps depend on each other and share the database.
    [Fact]
    public async Task Seed_data_is_loaded_in_two_steps_and_only_once()
    {
        _ = factory.CreateClient(); // starts the API: migrations and roles
        await using var scope = factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<RpmsDbContext>();

        await factory.Services.SeedDemoDataAsync(Config(null), SeedTestContent.Complete);
        Assert.False(await db.Organisations.AnyAsync());

        var password = factory.AdminPassword;
        await factory.Services.SeedDemoDataAsync(Config(password), Unwritten);
        Assert.Equal(5, await db.Organisations.CountAsync());
        Assert.False(await db.Projects.AnyAsync());

        await factory.Services.SeedDemoDataAsync(Config(password), SeedTestContent.Complete);
        await factory.Services.SeedDemoDataAsync(Config(password), SeedTestContent.Complete);

        Assert.Equal(5, await db.Organisations.CountAsync());
        var projects = await db.Projects.Include(p => p.Proposal).OrderBy(p => p.ProjectCode).ToListAsync();
        Assert.Equal(2, projects.Count);
        Assert.All(projects, p => Assert.Equal(ProjectStatus.Active, p.Status));
        Assert.All(projects, p => Assert.Equal(ProposalStatus.Approved, p.Proposal!.Status));

        var budget = await db.Budgets.Where(b => b.ProjectId == projects[0].ProjectId).SumAsync(b => b.PlannedAmount);
        Assert.Equal(420_000_000m, budget);

        var today = DateOnly.FromDateTime(DateTime.UtcNow.AddHours(7));
        Assert.All(projects, p => Assert.True(p.StartDate < today && today < p.EndDate));
        Assert.True(await db.Milestones.AnyAsync(m => m.DueDate < today && m.Status != MilestoneStatus.Completed));

        // BR-01: no seeded reviewer shares a faculty with the PI of the proposal.
        var units = await db.Organisations.ToDictionaryAsync(o => o.OrgId);
        var reviews = await db.Reviews.Include(r => r.Proposal).Include(r => r.Reviewer!.Researcher).ToListAsync();
        Assert.Equal(4, reviews.Count);
        Assert.All(reviews, r => Assert.NotEqual(
            FacultyRoot.Of(r.Proposal!.OrgId, units), FacultyRoot.Of(r.Reviewer!.Researcher!.OrgId, units)));

        var login = await factory.CreateClient().PostAsJsonAsync(
            "/api/v1/auth/login", new LoginRequest("an.nguyen@rpms.edu.vn", password));
        Assert.True(login.IsSuccessStatusCode);
    }
}

/// <summary>Dummy values for tests only; the real Seed Data values are written by a team member.</summary>
internal static class SeedTestContent
{
    private static readonly SeedReview Review = new([1m, 1m, 1m], "test", Recommendation.Fund);

    public static SeedContent Complete { get; } = new(
        new SeedProjectContent(Review, Review, new SeedDecision(420_000_000m, "test")),
        new SeedProjectContent(Review, Review, new SeedDecision(300_000_000m, "test")));
}
