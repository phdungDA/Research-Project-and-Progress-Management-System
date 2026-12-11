using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Rpms.Contracts.Auth;
using Rpms.Contracts.Users;
using Rpms.Domain;
using Rpms.Domain.Calls;
using Rpms.Domain.Enums;
using Rpms.Domain.Organisations;
using Rpms.Domain.Proposals;
using Rpms.Domain.Researchers;
using Rpms.Infrastructure.Persistence;
using Rpms.Tests.Infrastructure;

namespace Rpms.Tests.Reviews;

/// <summary>Test data and helpers shared by the tests of module B (master data and peer review).</summary>
public sealed class ModuleBWorld(RpmsApiFactory factory)
{
    public sealed record Account(HttpClient Client, int UserId, int ResearcherId, int ReviewerId);

    public async Task<T> DbAsync<T>(Func<RpmsDbContext, Task<T>> work)
    {
        await using var scope = factory.Services.CreateAsyncScope();
        return await work(scope.ServiceProvider.GetRequiredService<RpmsDbContext>());
    }

    public async Task<HttpClient> SignInAsync(string email, string password)
    {
        var client = factory.CreateClient();
        var response = await client.PostAsJsonAsync("/api/v1/auth/login", new LoginRequest(email, password));
        response.EnsureSuccessStatusCode();
        var login = (await response.Content.ReadFromJsonAsync<LoginResponse>())!;
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", login.AccessToken);
        return client;
    }

    public Task<int> UnitAsync(OrgType type = OrgType.Faculty, int? parentId = null) => DbAsync(async db =>
    {
        var unit = new Organisation
        {
            Code = $"U-{Guid.NewGuid():N}"[..20].ToUpperInvariant(), Name = "Unit", OrgType = type, ParentOrgId = parentId,
        };
        db.Organisations.Add(unit);
        await db.SaveChangesAsync();
        return unit.OrgId;
    });

    /// <summary>An account with one role (or two); with a researcher profile when <paramref name="orgId"/> is given.</summary>
    public async Task<Account> AccountAsync(string role, int? orgId = null, int? maxQuota = null, string? secondRole = null)
    {
        var admin = await SignInAsync(factory.AdminEmail, factory.AdminPassword);
        var email = $"b-{Guid.NewGuid():N}@rpms.test";
        var password = $"Aa1{Convert.ToHexString(RandomNumberGenerator.GetBytes(8))}";
        var response = await admin.PostAsJsonAsync("/api/v1/users", new CreateUserRequest(email, password, secondRole is null ? [role] : [role, secondRole]));
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        var userId = (await response.Content.ReadFromJsonAsync<UserResponse>())!.UserId;

        var (researcherId, reviewerId) = (0, 0);
        if (orgId is { } unit)
        {
            (researcherId, reviewerId) = await DbAsync(async db =>
            {
                var profile = new Researcher { UserId = userId, OrgId = unit, FullName = $"Dr {email[..10]}", Email = email };
                db.Researchers.Add(profile);
                await db.SaveChangesAsync();
                if (maxQuota is not { } quota)
                {
                    return (profile.ResearcherId, 0);
                }

                var reviewer = new Reviewer { ResearcherId = profile.ResearcherId, MaxQuota = quota };
                db.Reviewers.Add(reviewer);
                await db.SaveChangesAsync();
                return (profile.ResearcherId, reviewer.ReviewerId);
            });
        }

        return new Account(await SignInAsync(email, password), userId, researcherId, reviewerId);
    }

    public Task<Account> ReviewerAsync(int orgId, int maxQuota = 5) => AccountAsync(Roles.Reviewer, orgId, maxQuota);

    /// <summary>A published call with criteria 40/35/25 (max 10/10/5, SRS 6.3) and the given committee.</summary>
    public Task<(int CallId, int[] CriterionIds)> CallAsync(params int[] committeeUserIds) => DbAsync(async db =>
    {
        var call = new Call
        {
            Code = $"C-{Guid.NewGuid():N}"[..20].ToUpperInvariant(), Title = "Test call", FiscalYear = 2026,
            OpenDate = new DateOnly(2026, 1, 1), CloseDate = new DateOnly(2030, 12, 31), MaxBudget = 500_000_000m,
            Status = CallStatus.Published, CreatedAt = DateTime.UtcNow,
            Criteria =
            [
                new Criterion { Name = "Merit", WeightPercent = 40, MaxScore = 10 },
                new Criterion { Name = "Feasibility", WeightPercent = 35, MaxScore = 10 },
                new Criterion { Name = "Budget", WeightPercent = 25, MaxScore = 5 },
            ],
            Committee = committeeUserIds.Select(id => new CallCommittee { UserId = id }).ToList(),
        };
        db.Calls.Add(call);
        await db.SaveChangesAsync();
        return (call.CallId, call.Criteria.Select(c => c.CriterionId).ToArray());
    });

    public Task<int> ProposalAsync(
        int callId, int orgId, int piResearcherId, ProposalStatus status = ProposalStatus.Submitted) => DbAsync(async db =>
    {
        var proposal = new Proposal
        {
            CallId = callId, OrgId = orgId, Title = "Peer review test proposal",
            ResearchField = ResearchField.EngineeringTechnology, DurationMonths = 12, RequestedBudget = 100_000_000m,
            Status = status, CreatedAt = DateTime.UtcNow, UpdatedAt = DateTime.UtcNow, SubmittedAt = DateTime.UtcNow,
            Members = [new ProposalMember { ResearcherId = piResearcherId, IsPi = true }],
        };
        db.Proposals.Add(proposal);
        await db.SaveChangesAsync();
        return proposal.ProposalId;
    });

    public Task<ProposalStatus> ProposalStatusAsync(int proposalId) =>
        DbAsync(db => db.Proposals.Where(p => p.ProposalId == proposalId).Select(p => p.Status).SingleAsync());

    public Task<int> ReviewCountAsync(int proposalId) =>
        DbAsync(db => db.Reviews.CountAsync(r => r.ProposalId == proposalId));

    public Task<List<string>> HistoryAsync(WorkflowEntityType type, int entityId) => DbAsync(db =>
        db.WorkflowStatusHistory.Where(h => h.EntityType == type && h.EntityId == entityId)
            .OrderBy(h => h.HistoryId).Select(h => h.ToStatus).ToListAsync());

    public static async Task AssertProblemAsync(HttpResponseMessage response, HttpStatusCode status, string errorCode)
    {
        var text = await response.Content.ReadAsStringAsync();
        Assert.True(status == response.StatusCode, $"Expected {status}, got {response.StatusCode}: {text}");
        Assert.Equal(errorCode, JsonDocument.Parse(text).RootElement.GetProperty("errorCode").GetString());
    }

    public static async Task AssertValidationAsync(HttpResponseMessage response, string field)
    {
        var text = await response.Content.ReadAsStringAsync();
        Assert.True(HttpStatusCode.BadRequest == response.StatusCode, $"Expected 400, got {response.StatusCode}: {text}");
        var body = JsonDocument.Parse(text).RootElement;
        Assert.Equal(ErrorCodes.Validation, body.GetProperty("errorCode").GetString());
        Assert.True(body.GetProperty("errors").TryGetProperty(field, out _), $"errors has no '{field}': {text}");
    }

    public static async Task<T> ReadAsync<T>(HttpResponseMessage response, HttpStatusCode status = HttpStatusCode.OK)
    {
        var text = await response.Content.ReadAsStringAsync();
        Assert.True(status == response.StatusCode, $"Expected {status}, got {response.StatusCode}: {text}");
        return (await response.Content.ReadFromJsonAsync<T>())!;
    }
}
