using System.Net;
using System.Net.Http.Json;
using System.Security.Cryptography;
using Microsoft.EntityFrameworkCore;
using Rpms.Contracts.Calls;
using Rpms.Contracts.Common;
using Rpms.Contracts.Decisions;
using Rpms.Contracts.History;
using Rpms.Contracts.Organisations;
using Rpms.Contracts.Projects;
using Rpms.Contracts.Proposals;
using Rpms.Contracts.Researchers;
using Rpms.Contracts.Reviews;
using Rpms.Contracts.Users;
using Rpms.Domain;
using Rpms.Domain.Enums;
using Rpms.Tests.Infrastructure;
using Rpms.Tests.Reviews;
using static Rpms.Tests.Reviews.ModuleBWorld;

namespace Rpms.Tests.Workflow;

/// <summary>
/// The 9-step workflow of SRS 2.1 through the API, with a second review round. Steps 6–8 have no endpoint yet
/// (module C), so the milestones are completed in the database; replace that block with the API calls later.
/// </summary>
public class NineStepWorkflowTests(RpmsApiFactory factory) : IClassFixture<RpmsApiFactory>
{
    private readonly ModuleBWorld _world = new(factory);

    private sealed record Person(HttpClient Client, int UserId, int ResearcherId);

    [Fact]
    public async Task A_task_goes_from_the_call_to_closure_with_its_status_history()
    {
        var admin = await _world.SignInAsync(factory.AdminEmail, factory.AdminPassword);

        async Task<(HttpClient Client, int UserId, string Email)> AccountAsync(string role)
        {
            var email = $"wf-{Guid.NewGuid():N}@rpms.test";
            var password = $"Aa1{Convert.ToHexString(RandomNumberGenerator.GetBytes(8))}";
            var user = await ReadAsync<UserResponse>(
                await admin.PostAsJsonAsync("/api/v1/users", new CreateUserRequest(email, password, [role])),
                HttpStatusCode.Created);
            return (await _world.SignInAsync(email, password), user.UserId, email);
        }

        var office = (await AccountAsync(Roles.ResearchOffice)).Client;

        async Task<T> PostAsync<T>(HttpClient client, string url, object? body, HttpStatusCode status = HttpStatusCode.OK) =>
            await ReadAsync<T>(await client.PostAsJsonAsync($"/api/v1/{url}", body), status);

        async Task<int> UnitAsync(string name) => (await PostAsync<OrganisationResponse>(office, "organisations",
            new OrganisationRequest($"WF-{name}", name, "FACULTY"), HttpStatusCode.Created)).OrgId;

        async Task<Person> PersonAsync(string role, int orgId)
        {
            var account = await AccountAsync(role);
            var profile = await PostAsync<ResearcherResponse>(office, "researchers",
                new ResearcherRequest(orgId, role, account.Email, UserId: account.UserId), HttpStatusCode.Created);
            return new Person(account.Client, account.UserId, profile.ResearcherId);
        }

        var piUnit = await UnitAsync("A");
        var pi = await PersonAsync(Roles.PrincipalInvestigator, piUnit);
        var committee = await AccountAsync(Roles.Committee);
        var reviewers = new List<(Person Person, int ReviewerId)>();
        foreach (var unit in new[] { await UnitAsync("B"), await UnitAsync("C") })
        {
            var person = await PersonAsync(Roles.Reviewer, unit);
            var reviewer = await PostAsync<ReviewerResponse>(office, "reviewers",
                new CreateReviewerRequest(person.ResearcherId, 3), HttpStatusCode.Created);
            reviewers.Add((person, reviewer.ReviewerId));
        }

        // Step 1: publish the call.
        var today = DateOnly.FromDateTime(DateTime.UtcNow.AddHours(7));
        var call = await PostAsync<CallDetailResponse>(office, "calls", new CallRequest(
            "WF-CALL", "Workflow call", today.Year, today.AddDays(-1), today.AddDays(30), 500_000_000m),
            HttpStatusCode.Created);
        var withCriteria = await ReadAsync<CallDetailResponse>(await office.PutAsJsonAsync(
            $"/api/v1/calls/{call.CallId}/criteria",
            new ReplaceCriteriaRequest([new CriterionRequest("Merit", null, 100, 10)])));
        await ReadAsync<CallDetailResponse>(await office.PutAsJsonAsync(
            $"/api/v1/calls/{call.CallId}/committee", new ReplaceCommitteeRequest([committee.UserId])));
        await ReadAsync<CallDetailResponse>(await office.PatchAsync($"/api/v1/calls/{call.CallId}/publish", null));

        // Step 2: draft and submit.
        var proposal = await PostAsync<ProposalDetailResponse>(pi.Client, "proposals", new CreateProposalRequest(
            call.CallId, "A proposal that goes all the way", "ENGINEERING_TECHNOLOGY", 12,
            [new ProposalBudgetItemDto("PERSONNEL", 100_000_000m)], ["one", "two", "three"],
            [new ProposalMilestoneDto("M1", "Report", 12)]), HttpStatusCode.Created);
        var proposalUrl = $"proposals/{proposal.ProposalId}";
        await PostAsync<ProposalDetailResponse>(pi.Client, $"{proposalUrl}/submit", null);
        await ReadAsync<CallDetailResponse>(await office.PatchAsync($"/api/v1/calls/{call.CallId}/close", null));

        // Steps 3 and 4: assign and review. Used for both rounds.
        async Task ReviewRoundAsync()
        {
            var assigned = await PostAsync<List<ReviewSummaryResponse>>(office, $"{proposalUrl}/reviewers",
                new AssignReviewersRequest(reviewers.Select(r => r.ReviewerId).ToList()), HttpStatusCode.Created);
            foreach (var (person, reviewerId) in reviewers)
            {
                var url = $"reviews/{assigned.Single(r => r.ReviewerId == reviewerId).ReviewId}";
                await PostAsync<ReviewDetailResponse>(person.Client, $"{url}/accept", null);
                await ReadAsync<ReviewDetailResponse>(await person.Client.PutAsJsonAsync($"/api/v1/{url}/scores",
                    new SaveScoresRequest(
                        [new CriterionScoreRequest(withCriteria.Criteria[0].CriterionId, 8)], "Test comment", "FUND")));
                await PostAsync<ReviewDetailResponse>(person.Client, $"{url}/submit", null);
            }
        }

        // Step 5: the committee asks for a revision, then approves the resubmission.
        await ReviewRoundAsync();
        await PostAsync<DecisionResponse>(committee.Client, $"{proposalUrl}/decisions",
            new DecisionRequest("REVISION_REQUIRED", "Test"), HttpStatusCode.Created);
        await PostAsync<ProposalDetailResponse>(pi.Client, $"{proposalUrl}/submit", null); // after close_date: allowed
        await ReviewRoundAsync();
        var decision = await PostAsync<DecisionResponse>(committee.Client, $"{proposalUrl}/decisions",
            new DecisionRequest("APPROVED", "Test", 90_000_000m, today), HttpStatusCode.Created);
        var projectId = decision.ProjectId!.Value;
        Assert.Equal(2, decision.RoundNo);
        var project = await ReadAsync<ProjectDetailResponse>(await pi.Client.GetAsync($"/api/v1/projects/{projectId}"));
        Assert.Equal(("ACTIVE", 90_000_000m), (project.Project.Status, project.Project.ApprovedBudget));

        // Steps 6–8: no endpoint yet (module C).
        await _world.DbAsync(db => db.Milestones.Where(m => m.ProjectId == projectId).ExecuteUpdateAsync(u => u
            .SetProperty(m => m.CompletionPct, 100).SetProperty(m => m.Status, MilestoneStatus.Completed)));

        // Step 9: evaluate and close.
        await PostAsync<FinalEvaluationResponse>(committee.Client, $"projects/{projectId}/evaluation",
            new FinalEvaluationRequest(91), HttpStatusCode.Created);
        var closed = await ReadAsync<ProjectDetailResponse>(
            await office.PatchAsync($"/api/v1/projects/{projectId}/close", null));
        Assert.Equal(("CLOSED", "EXCELLENT"), (closed.Project.Status, closed.Evaluation!.Grade));

        async Task<IEnumerable<string>> HistoryAsync(string type, int id) =>
            (await ReadAsync<PagedResult<HistoryEntryResponse>>(
                await office.GetAsync($"/api/v1/history?entityType={type}&entityId={id}&sortDir=asc")))
            .Items.Select(h => h.ToStatus);

        Assert.Equal(
            ["DRAFT", "SUBMITTED", "UNDER_REVIEW", "REVISION_REQUIRED", "SUBMITTED", "UNDER_REVIEW", "APPROVED"],
            await HistoryAsync("PROPOSAL", proposal.ProposalId));
        Assert.Equal(["ACTIVE", "EVALUATED", "CLOSED"], await HistoryAsync("PROJECT", projectId));
        Assert.Equal(["DRAFT", "PUBLISHED", "CLOSED"], await HistoryAsync("CALL", call.CallId));
    }
}
