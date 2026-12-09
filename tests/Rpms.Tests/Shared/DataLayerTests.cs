using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Rpms.Application.Common;
using Rpms.Contracts.Common;
using Rpms.Domain;
using Rpms.Domain.Calls;
using Rpms.Domain.Enums;
using Rpms.Domain.Organisations;
using Rpms.Domain.Projects;
using Rpms.Domain.Proposals;
using Rpms.Domain.Researchers;
using Rpms.Domain.Reviews;
using Rpms.Infrastructure.Identity;
using Rpms.Infrastructure.Persistence;
using Rpms.Tests.Infrastructure;

namespace Rpms.Tests.Shared;

/// <summary>Record-level access, status history and paging against a real LocalDB database.</summary>
public class DataLayerTests(RpmsApiFactory factory) : IClassFixture<RpmsApiFactory>
{
    /// <summary>One call with a committee member, one proposal (PI + co-investigator), one project, one reviewer with a review.</summary>
    private sealed record Scenario(
        int CallId, int ProposalId, int ProjectId, int ReviewId,
        int PiUser, int MemberUser, int OutsiderUser, int ReviewerUser, int CommitteeUser, int OtherCommitteeUser);

    private async Task<int> CreateUserAsync(IServiceProvider sp, string tag)
    {
        var users = sp.GetRequiredService<UserManager<AppUser>>();
        var user = new AppUser { UserName = $"{tag}-{Guid.NewGuid():N}@rpms.test", Email = $"{tag}-{Guid.NewGuid():N}@rpms.test" };
        Assert.True((await users.CreateAsync(user, "Passw0rdOk")).Succeeded);
        return user.Id;
    }

    private async Task<Scenario> SeedAsync()
    {
        await using var scope = factory.Services.CreateAsyncScope();
        var sp = scope.ServiceProvider;
        var db = sp.GetRequiredService<RpmsDbContext>();
        var tag = Guid.NewGuid().ToString("N")[..8];

        var piUser = await CreateUserAsync(sp, "pi");
        var memberUser = await CreateUserAsync(sp, "member");
        var outsiderUser = await CreateUserAsync(sp, "outsider");
        var reviewerUser = await CreateUserAsync(sp, "reviewer");
        var committeeUser = await CreateUserAsync(sp, "committee");
        var otherCommitteeUser = await CreateUserAsync(sp, "committee2");

        var org = new Organisation { Code = $"ORG-{tag}", Name = "Test unit", OrgType = OrgType.Faculty };
        db.Organisations.Add(org);
        await db.SaveChangesAsync();

        Researcher Person(int? userId, string name) => new()
        {
            OrgId = org.OrgId, UserId = userId, FullName = name, Email = $"{name}-{tag}@rpms.test",
        };
        var pi = Person(piUser, "pi");
        var member = Person(memberUser, "member");
        var outsider = Person(outsiderUser, "outsider");
        var reviewerPerson = Person(reviewerUser, "reviewer");
        db.Researchers.AddRange(pi, member, outsider, reviewerPerson);
        await db.SaveChangesAsync();

        var reviewer = new Reviewer { ResearcherId = reviewerPerson.ResearcherId, MaxQuota = 3 };
        var call = new Call
        {
            Code = $"CALL-{tag}", Title = "Test call", FiscalYear = 2026,
            OpenDate = new DateOnly(2026, 1, 1), CloseDate = new DateOnly(2026, 6, 30),
            MaxBudget = 1_000_000_000m, Status = CallStatus.Published, CreatedAt = DateTime.UtcNow,
        };
        call.Committee.Add(new CallCommittee { UserId = committeeUser });
        db.Reviewers.Add(reviewer);
        db.Calls.Add(call);
        await db.SaveChangesAsync();

        var proposal = new Proposal
        {
            CallId = call.CallId, OrgId = org.OrgId, Title = "Test proposal", ResearchField = ResearchField.EngineeringTechnology,
            DurationMonths = 12, RequestedBudget = 100_000_000m, Status = ProposalStatus.UnderReview,
            CreatedAt = DateTime.UtcNow, UpdatedAt = DateTime.UtcNow,
        };
        proposal.Members.Add(new ProposalMember { ResearcherId = pi.ResearcherId, IsPi = true });
        proposal.Members.Add(new ProposalMember { ResearcherId = member.ResearcherId, IsPi = false });
        db.Proposals.Add(proposal);
        await db.SaveChangesAsync();

        var review = new Review
        {
            ProposalId = proposal.ProposalId, ReviewerId = reviewer.ReviewerId, RoundNo = 1, AssignedAt = DateTime.UtcNow,
        };
        var project = new Project
        {
            ProposalId = proposal.ProposalId, OrgId = org.OrgId, ProjectCode = $"P-{tag}",
            StartDate = new DateOnly(2026, 7, 1), EndDate = new DateOnly(2027, 6, 30),
        };
        db.Reviews.Add(review);
        db.Projects.Add(project);
        await db.SaveChangesAsync();

        return new Scenario(call.CallId, proposal.ProposalId, project.ProjectId, review.ReviewId,
            piUser, memberUser, outsiderUser, reviewerUser, committeeUser, otherCommitteeUser);
    }

    private (RecordAccessService Access, AsyncServiceScope Scope) AccessFor(int userId)
    {
        var scope = factory.Services.CreateAsyncScope();
        var access = new RecordAccessService(scope.ServiceProvider.GetRequiredService<RpmsDbContext>(), new FakeCurrentUser(userId));
        return (access, scope);
    }

    [Fact]
    public async Task Proposal_membership_and_pi_checks_follow_proposal_member()
    {
        var s = await SeedAsync();

        var (pi, piScope) = AccessFor(s.PiUser);
        var (member, memberScope) = AccessFor(s.MemberUser);
        var (outsider, outsiderScope) = AccessFor(s.OutsiderUser);
        await using (piScope) await using (memberScope) await using (outsiderScope)
        {
            Assert.True(await pi.IsProposalMemberAsync(s.ProposalId, default));
            Assert.True(await pi.IsProposalPiAsync(s.ProposalId, default));
            Assert.True(await member.IsProposalMemberAsync(s.ProposalId, default));
            Assert.False(await member.IsProposalPiAsync(s.ProposalId, default));
            Assert.False(await outsider.IsProposalMemberAsync(s.ProposalId, default));

            var forbidden = await Assert.ThrowsAsync<ForbiddenException>(() => member.EnsureProposalPiAsync(s.ProposalId, default));
            Assert.Equal(ErrorCodes.ForbiddenResource, forbidden.ErrorCode);
            var outside = await Assert.ThrowsAsync<ForbiddenException>(() => outsider.EnsureProposalMemberAsync(s.ProposalId, default));
            Assert.Equal(ErrorCodes.ForbiddenResource, outside.ErrorCode);
        }
    }

    [Fact]
    public async Task Project_checks_use_the_members_of_the_projects_proposal()
    {
        var s = await SeedAsync();

        var (pi, piScope) = AccessFor(s.PiUser);
        var (member, memberScope) = AccessFor(s.MemberUser);
        var (outsider, outsiderScope) = AccessFor(s.OutsiderUser);
        await using (piScope) await using (memberScope) await using (outsiderScope)
        {
            Assert.True(await pi.IsProjectPiAsync(s.ProjectId, default));
            Assert.True(await member.IsProjectMemberAsync(s.ProjectId, default));
            Assert.False(await member.IsProjectPiAsync(s.ProjectId, default));
            Assert.False(await outsider.IsProjectMemberAsync(s.ProjectId, default));

            var notPi = await Assert.ThrowsAsync<ForbiddenException>(() => member.EnsureProjectPiAsync(s.ProjectId, default));
            Assert.Equal(ErrorCodes.NotProjectPi, notPi.ErrorCode);
        }
    }

    [Fact]
    public async Task Reviewer_access_is_limited_to_assigned_reviews()
    {
        var s = await SeedAsync();

        var (reviewer, reviewerScope) = AccessFor(s.ReviewerUser);
        var (outsider, outsiderScope) = AccessFor(s.OutsiderUser);
        await using (reviewerScope) await using (outsiderScope)
        {
            Assert.True(await reviewer.IsAssignedReviewerAsync(s.ReviewId, default));
            Assert.True(await reviewer.IsAssignedToProposalAsync(s.ProposalId, default));
            Assert.False(await outsider.IsAssignedReviewerAsync(s.ReviewId, default));
            Assert.False(await outsider.IsAssignedToProposalAsync(s.ProposalId, default));
            await Assert.ThrowsAsync<ForbiddenException>(() => outsider.EnsureAssignedReviewerAsync(s.ReviewId, default));
        }

        await using var scope = factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<RpmsDbContext>();
        (await db.Reviews.SingleAsync(r => r.ReviewId == s.ReviewId)).Status = ReviewStatus.Declined;
        await db.SaveChangesAsync();
        var declined = new RecordAccessService(db, new FakeCurrentUser(s.ReviewerUser));
        Assert.False(await declined.IsAssignedToProposalAsync(s.ProposalId, default));
    }

    [Fact]
    public async Task Committee_access_follows_call_committee()
    {
        var s = await SeedAsync();

        var (committee, committeeScope) = AccessFor(s.CommitteeUser);
        var (other, otherScope) = AccessFor(s.OtherCommitteeUser);
        await using (committeeScope) await using (otherScope)
        {
            Assert.True(await committee.IsCallCommitteeAsync(s.CallId, default));
            Assert.True(await committee.IsProposalCommitteeAsync(s.ProposalId, default));
            Assert.True(await committee.IsProjectCommitteeAsync(s.ProjectId, default));
            Assert.False(await other.IsCallCommitteeAsync(s.CallId, default));
            Assert.False(await other.IsProjectCommitteeAsync(s.ProjectId, default));

            var error = await Assert.ThrowsAsync<ForbiddenException>(() => other.EnsureCallCommitteeAsync(s.CallId, default));
            Assert.Equal(ErrorCodes.CommitteeUnauthorized, error.ErrorCode);
        }
    }

    [Fact]
    public async Task Current_researcher_id_is_found_through_the_account()
    {
        var s = await SeedAsync();
        var (pi, piScope) = AccessFor(s.PiUser);
        var (committee, committeeScope) = AccessFor(s.CommitteeUser);
        await using (piScope) await using (committeeScope)
        {
            Assert.NotNull(await pi.GetCurrentResearcherIdAsync(default));
            Assert.Null(await committee.GetCurrentResearcherIdAsync(default));
        }
    }

    [Fact]
    public async Task Status_history_row_is_saved_with_the_business_change_in_one_save()
    {
        var s = await SeedAsync();
        await using var scope = factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<RpmsDbContext>();
        var history = new StatusHistoryService(db, new FakeCurrentUser(s.PiUser), TimeProvider.System);

        var proposal = await db.Proposals.SingleAsync(p => p.ProposalId == s.ProposalId);
        history.Record(WorkflowEntityType.Proposal, proposal.ProposalId, proposal.Status, ProposalStatus.RevisionRequired, "needs changes");
        proposal.Status = ProposalStatus.RevisionRequired;
        await db.SaveChangesAsync();

        var row = await db.WorkflowStatusHistory.AsNoTracking().SingleAsync(h => h.EntityId == s.ProposalId);
        Assert.Equal(WorkflowEntityType.Proposal, row.EntityType);
        Assert.Equal("UNDER_REVIEW", row.FromStatus);
        Assert.Equal("REVISION_REQUIRED", row.ToStatus);
        Assert.Equal(s.PiUser, row.ChangedBy);
        Assert.Equal("needs changes", row.Note);
        Assert.Equal(DateTimeKind.Utc, DateTime.SpecifyKind(row.ChangedAt, DateTimeKind.Utc).Kind);
    }

    [Fact]
    public async Task Status_history_is_not_written_when_the_business_change_fails()
    {
        var s = await SeedAsync();
        await using var scope = factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<RpmsDbContext>();
        var history = new StatusHistoryService(db, new FakeCurrentUser(s.PiUser), TimeProvider.System);

        var proposal = await db.Proposals.SingleAsync(p => p.ProposalId == s.ProposalId);
        history.Record(WorkflowEntityType.Proposal, proposal.ProposalId, ProposalStatus.UnderReview, ProposalStatus.Approved);
        proposal.DurationMonths = 1; // violates CK_Proposal_Duration (3–60)

        await Assert.ThrowsAsync<DbUpdateException>(() => db.SaveChangesAsync());

        await using var check = factory.Services.CreateAsyncScope();
        var checkDb = check.ServiceProvider.GetRequiredService<RpmsDbContext>();
        Assert.False(await checkDb.WorkflowStatusHistory.AnyAsync(h => h.EntityId == s.ProposalId));
    }

    [Fact]
    public async Task Paged_query_counts_and_slices_in_sql()
    {
        var prefix = $"PG{Guid.NewGuid():N}"[..10];
        await using var scope = factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<RpmsDbContext>();
        db.Organisations.AddRange(Enumerable.Range(1, 25).Select(i =>
            new Organisation { Code = $"{prefix}-{i:00}", Name = $"Unit {i:00}", OrgType = OrgType.Lab }));
        await db.SaveChangesAsync();

        var query = new ListQuery { Page = 3, PageSize = 10 };
        var page = await db.Organisations
            .Where(o => o.Code.StartsWith(prefix))
            .OrderBy(o => o.Code)
            .Select(o => o.Code)
            .ToPagedResultAsync(query, default);

        Assert.Equal(25, page.TotalCount);
        Assert.Equal(3, page.TotalPages);
        Assert.Equal(3, page.Page);
        Assert.Equal([$"{prefix}-21", $"{prefix}-22", $"{prefix}-23", $"{prefix}-24", $"{prefix}-25"], page.Items);
    }
}
