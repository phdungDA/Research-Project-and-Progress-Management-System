using System.Net;
using System.Net.Http.Json;
using Microsoft.EntityFrameworkCore;
using Rpms.Contracts.Common;
using Rpms.Contracts.Organisations;
using Rpms.Contracts.Researchers;
using Rpms.Domain;
using Rpms.Tests.Infrastructure;
using static Rpms.Tests.Reviews.ModuleBWorld;

namespace Rpms.Tests.Reviews;

/// <summary>Organisations, researchers and reviewers (SRS 7.2, 4.4).</summary>
public class MasterDataEndpointsTests(RpmsApiFactory factory) : IClassFixture<RpmsApiFactory>
{
    private const string Organisations = "/api/v1/organisations";
    private const string Researchers = "/api/v1/researchers";
    private const string Reviewers = "/api/v1/reviewers";

    private readonly ModuleBWorld _world = new(factory);

    private static string Code() => $"M-{Guid.NewGuid():N}"[..12].ToUpperInvariant();

    [Fact]
    public async Task Organisations_are_created_edited_and_listed()
    {
        var office = (await _world.AccountAsync(Roles.ResearchOffice)).Client;
        var code = Code();

        var response = await office.PostAsJsonAsync(Organisations, new OrganisationRequest(code, "Faculty", "FACULTY"));
        var faculty = await ReadAsync<OrganisationResponse>(response, HttpStatusCode.Created);
        Assert.NotNull(response.Headers.Location);
        var lab = await ReadAsync<OrganisationResponse>(await office.PostAsJsonAsync(
            Organisations, new OrganisationRequest(Code(), "Lab", "LAB", faculty.OrgId)), HttpStatusCode.Created);

        var children = await ReadAsync<PagedResult<OrganisationResponse>>(
            await office.GetAsync($"{Organisations}?parentOrgId={faculty.OrgId}&orgType=LAB"));
        Assert.Equal(lab.OrgId, Assert.Single(children.Items).OrgId);

        var updated = await ReadAsync<OrganisationResponse>(await office.PutAsJsonAsync(
            $"{Organisations}/{lab.OrgId}", new OrganisationRequest(lab.Code, "Renamed", "LAB", faculty.OrgId, IsActive: false)));
        Assert.Equal(("Renamed", false), (updated.Name, updated.IsActive));

        await AssertValidationAsync(
            await office.PostAsJsonAsync(Organisations, new OrganisationRequest(code, "Again", "FACULTY")), "code");
        await AssertValidationAsync(
            await office.PostAsJsonAsync(Organisations, new OrganisationRequest("bad code", "X", "SCHOOL")), "orgType");
        await AssertValidationAsync(await office.PutAsJsonAsync(
            $"{Organisations}/{faculty.OrgId}", new OrganisationRequest(code, "Faculty", "FACULTY", lab.OrgId)), "parentOrgId");
        await AssertProblemAsync(await office.PutAsJsonAsync(
                $"{Organisations}/{int.MaxValue}", new OrganisationRequest(Code(), "X", "FACULTY")),
            HttpStatusCode.NotFound, ErrorCodes.NotFound);
    }

    [Fact(Timeout = 30_000)]
    public async Task A_cycle_left_in_the_data_does_not_hang_the_parent_check()
    {
        var office = (await _world.AccountAsync(Roles.ResearchOffice)).Client;
        var first = await _world.UnitAsync();
        var second = await _world.UnitAsync(parentId: first);
        var third = await _world.UnitAsync();
        // Two edits at the same moment could each pass the check and together close a loop.
        await _world.DbAsync(db => db.Organisations.Where(o => o.OrgId == first)
            .ExecuteUpdateAsync(u => u.SetProperty(o => o.ParentOrgId, second)));

        var response = await office.PutAsJsonAsync(
            $"{Organisations}/{third}", new OrganisationRequest(Code(), "Third", "LAB", first));

        await AssertValidationAsync(response, "parentOrgId");
    }

    [Fact]
    public async Task Everyone_reads_organisations_but_only_office_and_admin_write()
    {
        var reviewer = (await _world.AccountAsync(Roles.Reviewer)).Client;

        Assert.Equal(HttpStatusCode.OK, (await reviewer.GetAsync(Organisations)).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden,
            (await reviewer.PostAsJsonAsync(Organisations, new OrganisationRequest(Code(), "X", "LAB"))).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await factory.CreateClient().GetAsync(Organisations)).StatusCode);
    }

    [Fact]
    public async Task Researchers_are_created_linked_to_an_account_and_listed_by_unit()
    {
        var office = (await _world.AccountAsync(Roles.ResearchOffice)).Client;
        var account = await _world.AccountAsync(Roles.Researcher);
        var unit = await _world.UnitAsync();
        var email = $"r-{Guid.NewGuid():N}@rpms.test";

        var created = await ReadAsync<ResearcherResponse>(await office.PostAsJsonAsync(Researchers,
            new ResearcherRequest(unit, "Test Person", email, "Dr", "0000-0002-1825-0097", account.UserId)),
            HttpStatusCode.Created);

        Assert.Equal(account.UserId, created.UserId);
        var page = await ReadAsync<PagedResult<ResearcherResponse>>(
            await account.Client.GetAsync($"{Researchers}?orgId={unit}&search=Test"));
        Assert.Equal(created.ResearcherId, Assert.Single(page.Items).ResearcherId);
        var one = await ReadAsync<ResearcherResponse>(
            await account.Client.GetAsync($"{Researchers}/{created.ResearcherId}"));
        Assert.Equal(email, one.Email);
        var updated = await ReadAsync<ResearcherResponse>(await office.PutAsJsonAsync(
            $"{Researchers}/{created.ResearcherId}", new ResearcherRequest(unit, "New Name", email, UserId: account.UserId)));
        Assert.Equal("New Name", updated.FullName);

        var other = $"r-{Guid.NewGuid():N}@rpms.test";
        await AssertValidationAsync(
            await office.PostAsJsonAsync(Researchers, new ResearcherRequest(unit, "Copy", email)), "email");
        await AssertValidationAsync(
            await office.PostAsJsonAsync(Researchers, new ResearcherRequest(int.MaxValue, "X", other)), "orgId");
        await AssertValidationAsync(
            await office.PostAsJsonAsync(Researchers, new ResearcherRequest(unit, "X", other, UserId: int.MaxValue)), "userId");
        await AssertValidationAsync(
            await office.PostAsJsonAsync(Researchers, new ResearcherRequest(unit, "X", other, UserId: account.UserId)), "userId");
        await AssertProblemAsync(await office.GetAsync($"{Researchers}/{int.MaxValue}"),
            HttpStatusCode.NotFound, ErrorCodes.NotFound);
        Assert.Equal(HttpStatusCode.Forbidden, (await account.Client.PostAsJsonAsync(
            Researchers, new ResearcherRequest(unit, "X", other))).StatusCode);
    }

    [Fact]
    public async Task Only_an_account_with_role_rev_can_be_registered_as_a_reviewer()
    {
        var office = (await _world.AccountAsync(Roles.ResearchOffice)).Client;
        var unit = await _world.UnitAsync();
        var researcher = await _world.AccountAsync(Roles.Researcher, unit);
        var person = await _world.AccountAsync(Roles.Reviewer, unit);

        await AssertValidationAsync(
            await office.PostAsJsonAsync(Reviewers, new CreateReviewerRequest(researcher.ResearcherId, 3)), "researcherId");
        await AssertValidationAsync(
            await office.PostAsJsonAsync(Reviewers, new CreateReviewerRequest(person.ResearcherId, 0)), "maxQuota");
        var created = await ReadAsync<ReviewerResponse>(await office.PostAsJsonAsync(
            Reviewers, new CreateReviewerRequest(person.ResearcherId, 3, "Vision")), HttpStatusCode.Created);
        await AssertValidationAsync(
            await office.PostAsJsonAsync(Reviewers, new CreateReviewerRequest(person.ResearcherId, 3)), "researcherId");

        Assert.Equal((3, 0, true), (created.MaxQuota, created.OpenReviews, created.IsActive));
        var page = await ReadAsync<PagedResult<ReviewerResponse>>(await office.GetAsync($"{Reviewers}?orgId={unit}"));
        Assert.Equal(created.ReviewerId, Assert.Single(page.Items).ReviewerId);
        Assert.Equal(HttpStatusCode.Forbidden, (await person.Client.GetAsync(Reviewers)).StatusCode);

        // A reviewer's profile cannot be moved to an account that cannot review.
        await AssertValidationAsync(await office.PutAsJsonAsync($"{Researchers}/{person.ResearcherId}",
            new ResearcherRequest(unit, "Unlinked", $"r-{Guid.NewGuid():N}@rpms.test")), "userId");
    }

    [Fact]
    public async Task The_account_of_a_proposal_member_cannot_be_unlinked()
    {
        var office = (await _world.AccountAsync(Roles.ResearchOffice)).Client;
        var unit = await _world.UnitAsync();
        var pi = await _world.AccountAsync(Roles.PrincipalInvestigator, unit);
        var (callId, _) = await _world.CallAsync();
        await _world.ProposalAsync(callId, unit, pi.ResearcherId);
        var url = $"{Researchers}/{pi.ResearcherId}";
        var email = $"r-{Guid.NewGuid():N}@rpms.test";

        await AssertValidationAsync(
            await office.PutAsJsonAsync(url, new ResearcherRequest(unit, "Unlinked", email)), "userId");

        Assert.Equal(pi.UserId, (await ReadAsync<ResearcherResponse>(await office.GetAsync(url))).UserId);
        await ReadAsync<ResearcherResponse>(await office.PutAsJsonAsync(
            url, new ResearcherRequest(unit, "Renamed", email, UserId: pi.UserId)));

        // Without a proposal the link can still be removed.
        var free = await _world.AccountAsync(Roles.Researcher, unit);
        var updated = await ReadAsync<ResearcherResponse>(await office.PutAsJsonAsync(
            $"{Researchers}/{free.ResearcherId}",
            new ResearcherRequest(unit, "Free", $"r-{Guid.NewGuid():N}@rpms.test")));
        Assert.Null(updated.UserId);
    }
}
