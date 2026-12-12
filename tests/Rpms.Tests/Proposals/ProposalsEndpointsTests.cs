using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Rpms.Contracts.Auth;
using Rpms.Contracts.Calls;
using Rpms.Contracts.Common;
using Rpms.Contracts.Proposals;
using Rpms.Contracts.Users;
using Rpms.Domain;
using Rpms.Domain.Enums;
using Rpms.Domain.Organisations;
using Rpms.Domain.Researchers;
using Rpms.Domain.Reviews;
using Rpms.Infrastructure.Persistence;
using Rpms.Tests.Infrastructure;

namespace Rpms.Tests.Proposals;

/// <summary>Proposals (SRS 7.2, 2.2, 4.4; BR-02, BR-03, BR-04, BR-10; TC-04, 05, 06, 19, 31).</summary>
public class ProposalsEndpointsTests(RpmsApiFactory factory) : IClassFixture<RpmsApiFactory>
{
    private const string ProposalsUrl = "/api/v1/proposals";

    private sealed record Person(HttpClient Client, int UserId, int ResearcherId, int OrgId);

    private static string NewPassword() => $"Aa1{Convert.ToHexString(RandomNumberGenerator.GetBytes(8))}";

    private static DateOnly VietnamToday => DateOnly.FromDateTime(DateTime.UtcNow.AddHours(7));

    // ---- helpers ----

    private async Task<T> DbAsync<T>(Func<RpmsDbContext, Task<T>> work)
    {
        await using var scope = factory.Services.CreateAsyncScope();
        return await work(scope.ServiceProvider.GetRequiredService<RpmsDbContext>());
    }

    private async Task<HttpClient> SignInAsync(string email, string password)
    {
        var client = factory.CreateClient();
        var response = await client.PostAsJsonAsync("/api/v1/auth/login", new LoginRequest(email, password));
        response.EnsureSuccessStatusCode();
        var login = (await response.Content.ReadFromJsonAsync<LoginResponse>())!;
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", login.AccessToken);
        return client;
    }

    /// <summary>An account with the given roles and, unless told otherwise, a researcher profile in its own unit.</summary>
    private async Task<Person> PersonAsync(string[] roles, bool researcher = true)
    {
        var admin = await SignInAsync(factory.AdminEmail, factory.AdminPassword);
        var email = $"p-{Guid.NewGuid():N}@rpms.test";
        var password = NewPassword();
        var response = await admin.PostAsJsonAsync("/api/v1/users", new CreateUserRequest(email, password, roles));
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        var userId = (await response.Content.ReadFromJsonAsync<UserResponse>())!.UserId;

        var (researcherId, orgId) = (0, 0);
        if (researcher)
        {
            (researcherId, orgId) = await DbAsync(async db =>
            {
                var org = new Organisation { Code = $"U-{Guid.NewGuid():N}"[..20], Name = "Unit", OrgType = OrgType.Faculty };
                db.Organisations.Add(org);
                await db.SaveChangesAsync();
                var profile = new Researcher { UserId = userId, OrgId = org.OrgId, FullName = $"Dr {email[..8]}", Email = email };
                db.Researchers.Add(profile);
                await db.SaveChangesAsync();
                return (profile.ResearcherId, org.OrgId);
            });
        }

        return new Person(await SignInAsync(email, password), userId, researcherId, orgId);
    }

    private Task<Person> PiAsync() => PersonAsync([Roles.PrincipalInvestigator]);

    private Task<Person> ResearcherAsync() => PersonAsync([Roles.Researcher]);

    private async Task<int> CallAsync(DateOnly? open = null, DateOnly? close = null, bool publish = true, decimal maxBudget = 500_000_000m)
    {
        var ro = (await PersonAsync([Roles.ResearchOffice], researcher: false)).Client;
        var created = await ro.PostAsJsonAsync("/api/v1/calls", new CallRequest(
            $"CALL-{Guid.NewGuid():N}"[..20].ToUpperInvariant(), "Institutional research call", 2026,
            open ?? VietnamToday.AddDays(-10), close ?? VietnamToday.AddDays(10), maxBudget));
        Assert.Equal(HttpStatusCode.Created, created.StatusCode);
        var callId = (await created.Content.ReadFromJsonAsync<CallDetailResponse>())!.CallId;
        if (publish)
        {
            await ro.PutAsJsonAsync($"/api/v1/calls/{callId}/criteria",
                new ReplaceCriteriaRequest([new("Quality", null, 100m, 10m)]));
            var published = await ro.PatchAsync($"/api/v1/calls/{callId}/publish", null);
            Assert.Equal(HttpStatusCode.OK, published.StatusCode);
        }

        return callId;
    }

    private static CreateProposalRequest NewRequest(int callId, int? piResearcherId = null, decimal personnel = 300_000_000m) => new(
        callId,
        "Deep learning for surface defect detection",
        "ENGINEERING_TECHNOLOGY",
        18,
        [new("PERSONNEL", personnel), new("EQUIPMENT", 100_000_000m)],
        ["deep learning", "vision", "quality control"],
        [new("M1", "Data set", 4), new("M2", "Model", 12)],
        piResearcherId);

    private static UpdateProposalRequest NewUpdate(ProposalDetailResponse p) => new(
        p.Title, p.ResearchField, p.DurationMonths, p.BudgetItems, p.Keywords, p.Milestones, p.RowVersion);

    private static async Task<ProposalDetailResponse> CreateAsync(Person person, CreateProposalRequest request)
    {
        var response = await person.Client.PostAsJsonAsync(ProposalsUrl, request);
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        return (await response.Content.ReadFromJsonAsync<ProposalDetailResponse>())!;
    }

    private static Task<HttpResponseMessage> SubmitAsync(Person person, int id) =>
        person.Client.PostAsync($"{ProposalsUrl}/{id}/submit", null);

    private static Task<HttpResponseMessage> CancelAsync(Person person, int id) =>
        person.Client.PostAsync($"{ProposalsUrl}/{id}/cancel", null);

    private static async Task<ProposalDetailResponse> ReadAsync(HttpResponseMessage response)
    {
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return (await response.Content.ReadFromJsonAsync<ProposalDetailResponse>())!;
    }

    private Task<int> SetStatusAsync(int proposalId, ProposalStatus status) =>
        DbAsync(db => db.Proposals.Where(p => p.ProposalId == proposalId)
            .ExecuteUpdateAsync(s => s.SetProperty(p => p.Status, status)));

    private Task<List<(string? From, string To)>> HistoryAsync(int proposalId) => DbAsync(async db =>
    {
        var rows = await db.WorkflowStatusHistory
            .Where(h => h.EntityType == WorkflowEntityType.Proposal && h.EntityId == proposalId)
            .OrderBy(h => h.HistoryId)
            .ToListAsync();
        return rows.Select(h => (h.FromStatus, h.ToStatus)).ToList();
    });

    private static async Task AssertValidationAsync(HttpResponseMessage response, params string[] fields)
    {
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        var body = JsonDocument.Parse(await response.Content.ReadAsStringAsync()).RootElement;
        Assert.Equal(ErrorCodes.Validation, body.GetProperty("errorCode").GetString());
        foreach (var field in fields)
        {
            Assert.True(body.GetProperty("errors").TryGetProperty(field, out _), $"errors has no '{field}'");
        }
    }

    private static async Task AssertProblemAsync(HttpResponseMessage response, HttpStatusCode status, string errorCode)
    {
        Assert.Equal(status, response.StatusCode);
        var body = JsonDocument.Parse(await response.Content.ReadAsStringAsync()).RootElement;
        Assert.Equal(errorCode, body.GetProperty("errorCode").GetString());
    }

    // ---- create ----

    [Fact]
    public async Task A_pi_creates_a_draft_and_becomes_its_pi()
    {
        var pi = await PiAsync();
        var callId = await CallAsync();

        var response = await pi.Client.PostAsJsonAsync(ProposalsUrl, NewRequest(callId));

        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        var json = await response.Content.ReadAsStringAsync();
        var p = (await response.Content.ReadFromJsonAsync<ProposalDetailResponse>())!;
        Assert.Equal($"/api/v1/proposals/{p.ProposalId}", response.Headers.Location!.OriginalString);
        Assert.Equal("DRAFT", p.Status);
        Assert.Equal(1, p.RoundNo);
        Assert.Equal(400_000_000m, p.RequestedBudget);
        Assert.Equal(pi.OrgId, p.OrgId);
        var member = Assert.Single(p.Members);
        Assert.True(member.IsPi);
        Assert.Equal(pi.ResearcherId, member.ResearcherId);
        Assert.Equal(["deep learning", "quality control", "vision"], p.Keywords);
        Assert.Equal(["M1", "M2"], p.Milestones.Select(m => m.Code));
        Assert.EndsWith("Z", JsonDocument.Parse(json).RootElement.GetProperty("createdAt").GetString());
        Assert.Equal([(null, "DRAFT")], await HistoryAsync(p.ProposalId));
    }

    [Fact]
    public async Task A_researcher_must_choose_a_pi_who_holds_role_pi()
    {
        var researcher = await ResearcherAsync();
        var otherResearcher = await ResearcherAsync();
        var pi = await PiAsync();
        var callId = await CallAsync();

        var none = await researcher.Client.PostAsJsonAsync(ProposalsUrl, NewRequest(callId));
        var notPi = await researcher.Client.PostAsJsonAsync(ProposalsUrl, NewRequest(callId, otherResearcher.ResearcherId));
        var unknown = await researcher.Client.PostAsJsonAsync(ProposalsUrl, NewRequest(callId, 999999));
        var ok = await CreateAsync(researcher, NewRequest(callId, pi.ResearcherId));

        await AssertProblemAsync(none, HttpStatusCode.UnprocessableEntity, ErrorCodes.PiRequiredSingle);
        await AssertProblemAsync(notPi, HttpStatusCode.UnprocessableEntity, ErrorCodes.PiRoleRequired);
        await AssertValidationAsync(unknown, "piResearcherId");
        Assert.Equal([(pi.ResearcherId, true), (researcher.ResearcherId, false)], ok.Members.Select(m => (m.ResearcherId, m.IsPi)));
        Assert.Equal(pi.OrgId, ok.OrgId);
    }

    [Fact]
    public async Task A_pi_cannot_name_someone_else_as_pi()
    {
        var pi = await PiAsync();
        var other = await PiAsync();
        var callId = await CallAsync();

        var response = await pi.Client.PostAsJsonAsync(ProposalsUrl, NewRequest(callId, other.ResearcherId));

        await AssertValidationAsync(response, "piResearcherId");
    }

    [Fact]
    public async Task Create_needs_a_researcher_profile_a_published_call_and_an_existing_call()
    {
        var noProfile = await PersonAsync([Roles.PrincipalInvestigator], researcher: false);
        var pi = await PiAsync();
        var draftCall = await CallAsync(publish: false);
        var callId = await CallAsync();

        await AssertProblemAsync(await noProfile.Client.PostAsJsonAsync(ProposalsUrl, NewRequest(callId)),
            HttpStatusCode.Forbidden, ErrorCodes.ForbiddenResource);
        await AssertProblemAsync(await pi.Client.PostAsJsonAsync(ProposalsUrl, NewRequest(draftCall)),
            HttpStatusCode.Conflict, ErrorCodes.InvalidStateTransition);
        await AssertValidationAsync(await pi.Client.PostAsJsonAsync(ProposalsUrl, NewRequest(999999)), "callId");
    }

    [Fact]
    public async Task Create_with_content_that_breaks_the_xsd_rules_returns_400()
    {
        var pi = await PiAsync();
        var bad = new CreateProposalRequest(
            1, "Short", "ASTROLOGY", 2,
            [new("PERSONNEL", 10m), new("personnel", 5m)],
            ["one", "ONE"],
            [new("m 1", "", 1)]);

        var response = await pi.Client.PostAsJsonAsync(ProposalsUrl, bad);

        await AssertValidationAsync(response, "title", "researchField", "durationMonths", "budgetItems", "keywords", "milestones");
    }

    [Fact]
    public async Task A_milestone_after_the_end_of_the_project_and_missing_lists_return_400()
    {
        var pi = await PiAsync();

        var late = await pi.Client.PostAsJsonAsync(ProposalsUrl, NewRequest(1) with { Milestones = [new("M1", "Too late", 19)] });
        var empty = await pi.Client.PostAsJsonAsync(ProposalsUrl,
            new { callId = 1, title = "A long enough title", researchField = "HUMANITIES", durationMonths = 12 });

        await AssertValidationAsync(late, "milestones");
        await AssertValidationAsync(empty, "budgetItems", "keywords", "milestones");
    }

    // ---- update ----

    [Fact]
    public async Task A_member_replaces_the_content_of_a_draft()
    {
        var researcher = await ResearcherAsync();
        var pi = await PiAsync();
        var p = await CreateAsync(researcher, NewRequest(await CallAsync(), pi.ResearcherId));

        var update = NewUpdate(p) with
        {
            Title = "Renamed proposal title",
            ResearchField = "HUMANITIES",
            DurationMonths = 24,
            BudgetItems = [new("PERSONNEL", 50m), new("TRAVEL", 25.5m)],
            Keywords = ["Deep Learning", "history", "archives"],
            Milestones = [new("M2", "Model v2", 20), new("M3", "Report", 24)],
        };
        var updated = await ReadAsync(await researcher.Client.PutAsJsonAsync($"{ProposalsUrl}/{p.ProposalId}", update));

        Assert.Equal("Renamed proposal title", updated.Title);
        Assert.Equal("HUMANITIES", updated.ResearchField);
        Assert.Equal(75.5m, updated.RequestedBudget);
        Assert.Equal(["PERSONNEL", "TRAVEL"], updated.BudgetItems.Select(i => i.Category));
        Assert.Equal(["archives", "deep learning", "history"], updated.Keywords, StringComparer.OrdinalIgnoreCase);
        Assert.Equal([("M2", "Model v2", 20), ("M3", "Report", 24)], updated.Milestones.Select(m => (m.Code, m.Title, m.TargetMonth)));
        Assert.NotEqual(p.RowVersion, updated.RowVersion);
    }

    [Fact]
    public async Task Update_with_an_old_row_version_returns_409_concurrency_conflict()
    {
        var pi = await PiAsync();
        var p = await CreateAsync(pi, NewRequest(await CallAsync()));
        // Only a child row changes, yet the row version must move.
        var first = await pi.Client.PutAsJsonAsync($"{ProposalsUrl}/{p.ProposalId}",
            NewUpdate(p) with { Keywords = ["alpha", "beta", "gamma"] });

        var stale = await pi.Client.PutAsJsonAsync($"{ProposalsUrl}/{p.ProposalId}", NewUpdate(p));

        Assert.Equal(HttpStatusCode.OK, first.StatusCode);
        await AssertProblemAsync(stale, HttpStatusCode.Conflict, ErrorCodes.ConcurrencyConflict);
    }

    [Fact]
    public async Task Update_is_for_members_and_only_while_draft_or_revision_required()
    {
        var pi = await PiAsync();
        var outsider = await PiAsync();
        var p = await CreateAsync(pi, NewRequest(await CallAsync()));

        var forbidden = await outsider.Client.PutAsJsonAsync($"{ProposalsUrl}/{p.ProposalId}", NewUpdate(p));
        await SetStatusAsync(p.ProposalId, ProposalStatus.UnderReview);
        var locked = await pi.Client.PutAsJsonAsync($"{ProposalsUrl}/{p.ProposalId}", NewUpdate(p));
        await SetStatusAsync(p.ProposalId, ProposalStatus.RevisionRequired);
        var current = (await pi.Client.GetFromJsonAsync<ProposalDetailResponse>($"{ProposalsUrl}/{p.ProposalId}"))!;
        var revised = await pi.Client.PutAsJsonAsync($"{ProposalsUrl}/{p.ProposalId}", NewUpdate(current));

        await AssertProblemAsync(forbidden, HttpStatusCode.Forbidden, ErrorCodes.ForbiddenResource);
        await AssertProblemAsync(locked, HttpStatusCode.Conflict, ErrorCodes.InvalidStateTransition);
        Assert.Equal(HttpStatusCode.OK, revised.StatusCode);
    }

    // ---- members (BR-02) ----

    [Fact]
    public async Task The_pi_adds_and_removes_co_investigators()
    {
        var pi = await PiAsync();
        var a = await ResearcherAsync();
        var b = await ResearcherAsync();
        var p = await CreateAsync(pi, NewRequest(await CallAsync()));
        var url = $"{ProposalsUrl}/{p.ProposalId}/members";

        var added = await ReadAsync(await pi.Client.PutAsJsonAsync(url,
            new ReplaceMembersRequest([new(pi.ResearcherId, true), new(a.ResearcherId, false)])));
        var swapped = await ReadAsync(await pi.Client.PutAsJsonAsync(url,
            new ReplaceMembersRequest([new(pi.ResearcherId, true), new(b.ResearcherId, false)])));

        Assert.Equal([pi.ResearcherId, a.ResearcherId], added.Members.Select(m => m.ResearcherId));
        Assert.Equal([pi.ResearcherId, b.ResearcherId], swapped.Members.Select(m => m.ResearcherId));
    }

    [Fact]
    public async Task Members_cannot_remove_replace_or_double_the_pi()
    {
        var pi = await PiAsync();
        var other = await PiAsync();
        var p = await CreateAsync(pi, NewRequest(await CallAsync()));
        var url = $"{ProposalsUrl}/{p.ProposalId}/members";
        ProposalMemberRequest[][] lists =
        [
            [new(other.ResearcherId, false)],
            [new(pi.ResearcherId, false), new(other.ResearcherId, true)],
            [new(pi.ResearcherId, true), new(other.ResearcherId, true)],
        ];

        foreach (var list in lists)
        {
            await AssertProblemAsync(await pi.Client.PutAsJsonAsync(url, new ReplaceMembersRequest(list)),
                HttpStatusCode.UnprocessableEntity, ErrorCodes.PiRequiredSingle);
        }

        await AssertValidationAsync(await pi.Client.PutAsJsonAsync(url,
            new ReplaceMembersRequest([new(pi.ResearcherId, true), new(999999, false)])), "members");
        await AssertValidationAsync(await pi.Client.PutAsJsonAsync(url,
            new ReplaceMembersRequest([new(pi.ResearcherId, true), new(pi.ResearcherId, false)])), "members");
    }

    [Fact]
    public async Task Only_the_pi_of_the_proposal_may_use_the_pi_endpoints()
    {
        var pi = await PiAsync();
        var member = await PiAsync(); // holds ROLE_PI but is only a co-investigator here
        var p = await CreateAsync(pi, NewRequest(await CallAsync()));
        await pi.Client.PutAsJsonAsync($"{ProposalsUrl}/{p.ProposalId}/members",
            new ReplaceMembersRequest([new(pi.ResearcherId, true), new(member.ResearcherId, false)]));
        var list = new ReplaceMembersRequest([new(pi.ResearcherId, true)]);

        HttpResponseMessage[] responses =
        [
            await member.Client.PutAsJsonAsync($"{ProposalsUrl}/{p.ProposalId}/members", list),
            await SubmitAsync(member, p.ProposalId),
            await CancelAsync(member, p.ProposalId),
            await member.Client.DeleteAsync($"{ProposalsUrl}/{p.ProposalId}"),
        ];

        foreach (var response in responses)
        {
            await AssertProblemAsync(response, HttpStatusCode.Forbidden, ErrorCodes.NotProjectPi);
        }
    }

    /// <summary>TC-24: is_pi = true on a member without ROLE_PI → 422 ERR_PI_ROLE_REQUIRED.</summary>
    [Fact]
    public async Task TC24_a_member_without_role_pi_cannot_be_flagged_as_pi()
    {
        var pi = await PiAsync();
        var researcher = await ResearcherAsync();
        var p = await CreateAsync(pi, NewRequest(await CallAsync()));
        var url = $"{ProposalsUrl}/{p.ProposalId}/members";
        ProposalMemberRequest[][] lists =
        [
            [new(pi.ResearcherId, true), new(researcher.ResearcherId, true)],
            [new(pi.ResearcherId, false), new(researcher.ResearcherId, true)],
        ];

        foreach (var list in lists)
        {
            await AssertProblemAsync(await pi.Client.PutAsJsonAsync(url, new ReplaceMembersRequest(list)),
                HttpStatusCode.UnprocessableEntity, ErrorCodes.PiRoleRequired);
        }
    }

    /// <summary>TC-16: edit a SUBMITTED proposal → 409 ERR_INVALID_STATE_TRANSITION.</summary>
    [Fact]
    public async Task TC16_a_submitted_proposal_cannot_be_edited()
    {
        var pi = await PiAsync();
        var p = await CreateAsync(pi, NewRequest(await CallAsync()));
        var submitted = await ReadAsync(await SubmitAsync(pi, p.ProposalId));
        var url = $"{ProposalsUrl}/{p.ProposalId}";

        await AssertProblemAsync(await pi.Client.PutAsJsonAsync(url, NewUpdate(submitted)),
            HttpStatusCode.Conflict, ErrorCodes.InvalidStateTransition);
        await AssertProblemAsync(await pi.Client.PutAsJsonAsync($"{url}/members", new ReplaceMembersRequest([new(pi.ResearcherId, true)])),
            HttpStatusCode.Conflict, ErrorCodes.InvalidStateTransition);
    }

    /// <summary>TC-33: 23:59 on close_date (Vietnam time) succeeds; 00:01 the next day → 422.</summary>
    [Fact]
    public async Task TC33_the_submission_window_ends_at_midnight_in_vietnam()
    {
        var pi = await PiAsync();
        var close = VietnamToday.AddDays(5);
        var callId = await CallAsync(close: close);
        var inTime = await CreateAsync(pi, NewRequest(callId));
        var late = await CreateAsync(pi, NewRequest(callId));
        var closeInVietnam = new DateTimeOffset(close.ToDateTime(new TimeOnly(23, 59)), TimeSpan.FromHours(7));

        try
        {
            factory.Clock.Now = closeInVietnam;
            var first = await SubmitAsync(pi, inTime.ProposalId);
            factory.Clock.Now = closeInVietnam.AddMinutes(2);
            var second = await SubmitAsync(pi, late.ProposalId);

            Assert.Equal(HttpStatusCode.OK, first.StatusCode);
            await AssertProblemAsync(second, HttpStatusCode.UnprocessableEntity, ErrorCodes.InvalidDateRange);
        }
        finally
        {
            factory.Clock.Now = null;
        }
    }

    /// <summary>TC-22 (expired part): a token issued more than 60 minutes ago → 401.</summary>
    [Fact]
    public async Task TC22_an_expired_token_returns_401()
    {
        HttpClient expired;
        try
        {
            factory.Clock.Now = DateTimeOffset.UtcNow.AddMinutes(-65);
            expired = await SignInAsync(factory.AdminEmail, factory.AdminPassword);
        }
        finally
        {
            factory.Clock.Now = null;
        }

        Assert.Equal(HttpStatusCode.Unauthorized, (await expired.GetAsync(ProposalsUrl)).StatusCode);
    }

    // ---- submit ----

    [Fact]
    public async Task Submit_moves_a_draft_to_submitted_once()
    {
        var pi = await PiAsync();
        var p = await CreateAsync(pi, NewRequest(await CallAsync()));

        var submitted = await ReadAsync(await SubmitAsync(pi, p.ProposalId));
        var again = await SubmitAsync(pi, p.ProposalId);

        Assert.Equal("SUBMITTED", submitted.Status);
        Assert.Equal(1, submitted.RoundNo);
        Assert.NotNull(submitted.SubmittedAt);
        await AssertProblemAsync(again, HttpStatusCode.Conflict, ErrorCodes.InvalidStateTransition);
        Assert.Equal([(null, "DRAFT"), ("DRAFT", "SUBMITTED")], await HistoryAsync(p.ProposalId));
    }

    [Fact]
    public async Task Submit_accepts_the_first_and_last_day_of_the_call_window()
    {
        var pi = await PiAsync();
        var opensToday = await CreateAsync(pi, NewRequest(await CallAsync(VietnamToday, VietnamToday.AddDays(1))));
        var closesToday = await CreateAsync(pi, NewRequest(await CallAsync(VietnamToday.AddDays(-1), VietnamToday)));

        Assert.Equal(HttpStatusCode.OK, (await SubmitAsync(pi, opensToday.ProposalId)).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await SubmitAsync(pi, closesToday.ProposalId)).StatusCode);
    }

    [Fact]
    public async Task A_failed_creation_keeps_no_proposal()
    {
        var pi = await PiAsync();
        var request = NewRequest(await CallAsync());

        // The history row is written after the proposal and its lines, in the same transaction.
        var response = await factory.WhileFailingAsync("Workflow_Status_History", "entity_type <> 'PROPOSAL'",
            () => pi.Client.PostAsJsonAsync(ProposalsUrl, request));

        Assert.Equal(HttpStatusCode.InternalServerError, response.StatusCode);
        Assert.False(await DbAsync(db => db.Proposals.AnyAsync(p => p.CallId == request.CallId)));
    }

    [Fact]
    public async Task A_failed_submission_leaves_the_proposal_in_draft()
    {
        var pi = await PiAsync();
        var p = await CreateAsync(pi, NewRequest(await CallAsync()));

        var response = await factory.WhileFailingAsync("Workflow_Status_History", "entity_type <> 'PROPOSAL'",
            () => SubmitAsync(pi, p.ProposalId));

        Assert.Equal(HttpStatusCode.InternalServerError, response.StatusCode);
        var after = await ReadAsync(await pi.Client.GetAsync($"{ProposalsUrl}/{p.ProposalId}"));
        Assert.Equal("DRAFT", after.Status);
        Assert.Null(after.SubmittedAt);
        Assert.Equal(HttpStatusCode.OK, (await SubmitAsync(pi, p.ProposalId)).StatusCode);
    }

    /// <summary>TC-04: submit a proposal without a PI → 422 ERR_PI_REQUIRED_SINGLE.</summary>
    [Fact]
    public async Task TC04_submit_without_a_pi_returns_422()
    {
        var pi = await PiAsync();
        var p = await CreateAsync(pi, NewRequest(await CallAsync()));
        await DbAsync(db => db.ProposalMembers.Where(m => m.ProposalId == p.ProposalId)
            .ExecuteUpdateAsync(s => s.SetProperty(m => m.IsPi, false)));

        var response = await SubmitAsync(pi, p.ProposalId);

        await AssertProblemAsync(response, HttpStatusCode.UnprocessableEntity, ErrorCodes.PiRequiredSingle);
    }

    /// <summary>TC-05: submit a proposal above max_budget → 422 ERR_BUDGET_EXCEEDED; the maximum itself is allowed.</summary>
    [Fact]
    public async Task TC05_submit_above_the_call_maximum_returns_422()
    {
        var pi = await PiAsync();
        var callId = await CallAsync(maxBudget: 400_000_000m);
        var over = await CreateAsync(pi, NewRequest(callId, personnel: 300_000_000.01m));
        var exact = await CreateAsync(pi, NewRequest(callId));

        await AssertProblemAsync(await SubmitAsync(pi, over.ProposalId), HttpStatusCode.UnprocessableEntity, ErrorCodes.BudgetExceeded);
        Assert.Equal(HttpStatusCode.OK, (await SubmitAsync(pi, exact.ProposalId)).StatusCode);
    }

    /// <summary>TC-06: submit after close_date → 422 ERR_INVALID_DATE_RANGE; the same before open_date.</summary>
    [Fact]
    public async Task TC06_submit_outside_the_call_window_returns_422()
    {
        var pi = await PiAsync();
        var late = await CreateAsync(pi, NewRequest(await CallAsync(VietnamToday.AddDays(-10), VietnamToday.AddDays(-1))));
        var early = await CreateAsync(pi, NewRequest(await CallAsync(VietnamToday.AddDays(1), VietnamToday.AddDays(10))));

        await AssertProblemAsync(await SubmitAsync(pi, late.ProposalId), HttpStatusCode.UnprocessableEntity, ErrorCodes.InvalidDateRange);
        await AssertProblemAsync(await SubmitAsync(pi, early.ProposalId), HttpStatusCode.UnprocessableEntity, ErrorCodes.InvalidDateRange);
    }

    [Fact]
    public async Task A_closed_call_refuses_first_submissions_but_not_resubmissions()
    {
        var pi = await PiAsync();
        var callId = await CallAsync();
        var draft = await CreateAsync(pi, NewRequest(callId));
        var revision = await CreateAsync(pi, NewRequest(callId));
        await SetStatusAsync(revision.ProposalId, ProposalStatus.RevisionRequired);
        await DbAsync(db => db.Calls.Where(c => c.CallId == callId)
            .ExecuteUpdateAsync(s => s.SetProperty(c => c.Status, CallStatus.Closed)
                .SetProperty(c => c.CloseDate, VietnamToday.AddDays(-1))));

        var refused = await SubmitAsync(pi, draft.ProposalId);
        var resubmitted = await ReadAsync(await SubmitAsync(pi, revision.ProposalId));

        await AssertProblemAsync(refused, HttpStatusCode.Conflict, ErrorCodes.InvalidStateTransition);
        Assert.Equal("SUBMITTED", resubmitted.Status);
        Assert.Equal(2, resubmitted.RoundNo);
        Assert.Equal(("REVISION_REQUIRED", "SUBMITTED"), (await HistoryAsync(revision.ProposalId))[^1]);
    }

    // ---- cancel and delete ----

    [Fact]
    public async Task The_pi_withdraws_a_draft_or_submitted_proposal_only_once()
    {
        var pi = await PiAsync();
        var callId = await CallAsync();
        var draft = await CreateAsync(pi, NewRequest(callId));
        var submitted = await CreateAsync(pi, NewRequest(callId));
        await SubmitAsync(pi, submitted.ProposalId);

        var cancelledDraft = await ReadAsync(await CancelAsync(pi, draft.ProposalId));
        var cancelledSubmitted = await ReadAsync(await CancelAsync(pi, submitted.ProposalId));
        var twice = await CancelAsync(pi, draft.ProposalId);

        Assert.Equal("CANCELLED", cancelledDraft.Status);
        Assert.Equal("CANCELLED", cancelledSubmitted.Status);
        await AssertProblemAsync(twice, HttpStatusCode.Conflict, ErrorCodes.InvalidStateTransition);
        Assert.Equal(("SUBMITTED", "CANCELLED"), (await HistoryAsync(submitted.ProposalId))[^1]);
    }

    /// <summary>SRS 2.2: instead of resubmitting, the PI may withdraw a proposal that needs revision.</summary>
    [Fact]
    public async Task The_pi_withdraws_a_proposal_that_needs_revision_instead_of_resubmitting()
    {
        var pi = await PiAsync();
        var callId = await CallAsync();
        var revision = await CreateAsync(pi, NewRequest(callId));
        await SetStatusAsync(revision.ProposalId, ProposalStatus.RevisionRequired);

        var cancelled = await ReadAsync(await CancelAsync(pi, revision.ProposalId));

        Assert.Equal("CANCELLED", cancelled.Status);
        Assert.Equal(("REVISION_REQUIRED", "CANCELLED"), (await HistoryAsync(revision.ProposalId))[^1]);
        await AssertProblemAsync(await SubmitAsync(pi, revision.ProposalId), HttpStatusCode.Conflict, ErrorCodes.InvalidStateTransition);
    }

    [Theory]
    [InlineData(ProposalStatus.UnderReview)]
    [InlineData(ProposalStatus.Approved)]
    [InlineData(ProposalStatus.Rejected)]
    public async Task A_proposal_under_review_or_decided_cannot_be_withdrawn(ProposalStatus status)
    {
        var pi = await PiAsync();
        var proposal = await CreateAsync(pi, NewRequest(await CallAsync()));
        await SetStatusAsync(proposal.ProposalId, status);

        await AssertProblemAsync(await CancelAsync(pi, proposal.ProposalId), HttpStatusCode.Conflict, ErrorCodes.InvalidStateTransition);
    }

    /// <summary>TC-31 (proposal part): DELETE on a SUBMITTED proposal → 409; a DRAFT is removed with its rows.</summary>
    [Fact]
    public async Task TC31_only_a_draft_can_be_deleted()
    {
        var pi = await PiAsync();
        var callId = await CallAsync();
        var draft = await CreateAsync(pi, NewRequest(callId));
        var submitted = await CreateAsync(pi, NewRequest(callId));
        await SubmitAsync(pi, submitted.ProposalId);

        var deleted = await pi.Client.DeleteAsync($"{ProposalsUrl}/{draft.ProposalId}");
        var refused = await pi.Client.DeleteAsync($"{ProposalsUrl}/{submitted.ProposalId}");

        Assert.Equal(HttpStatusCode.NoContent, deleted.StatusCode);
        await AssertProblemAsync(refused, HttpStatusCode.Conflict, ErrorCodes.InvalidStateTransition);
        Assert.False(await DbAsync(db => db.ProposalKeywords.AnyAsync(k => k.ProposalId == draft.ProposalId)));
        Assert.Equal(HttpStatusCode.NotFound, (await pi.Client.GetAsync($"{ProposalsUrl}/{draft.ProposalId}")).StatusCode);
    }

    // ---- scope (SRS 4.4) ----

    /// <summary>TC-19: a non-member reading a proposal → 403, and the list does not show it.</summary>
    [Fact]
    public async Task TC19_a_non_member_cannot_read_a_proposal_or_see_it_listed()
    {
        var pi = await PiAsync();
        var outsider = await ResearcherAsync();
        var p = await CreateAsync(pi, NewRequest(await CallAsync()));

        var response = await outsider.Client.GetAsync($"{ProposalsUrl}/{p.ProposalId}");
        var listed = (await outsider.Client.GetFromJsonAsync<PagedResult<ProposalSummaryResponse>>(ProposalsUrl))!;

        await AssertProblemAsync(response, HttpStatusCode.Forbidden, ErrorCodes.ForbiddenResource);
        Assert.Empty(listed.Items);
    }

    [Fact]
    public async Task Research_office_admin_and_the_call_committee_can_read()
    {
        var pi = await PiAsync();
        var callId = await CallAsync();
        var p = await CreateAsync(pi, NewRequest(callId));
        var ro = await PersonAsync([Roles.ResearchOffice], researcher: false);
        var com = await PersonAsync([Roles.Committee], researcher: false);
        var otherCom = await PersonAsync([Roles.Committee], researcher: false);
        await ro.Client.PutAsJsonAsync($"/api/v1/calls/{callId}/committee", new ReplaceCommitteeRequest([com.UserId]));
        var admin = await SignInAsync(factory.AdminEmail, factory.AdminPassword);
        var url = $"{ProposalsUrl}/{p.ProposalId}";

        Assert.Equal(HttpStatusCode.OK, (await ro.Client.GetAsync(url)).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await admin.GetAsync(url)).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await com.Client.GetAsync(url)).StatusCode);
        await AssertProblemAsync(await otherCom.Client.GetAsync(url), HttpStatusCode.Forbidden, ErrorCodes.ForbiddenResource);
        var listed = (await com.Client.GetFromJsonAsync<PagedResult<ProposalSummaryResponse>>(ProposalsUrl))!;
        Assert.Equal([p.ProposalId], listed.Items.Select(x => x.ProposalId));
    }

    [Fact]
    public async Task A_reviewer_reads_the_proposal_only_after_confirming_no_coi()
    {
        var pi = await PiAsync();
        var reviewer = await PersonAsync([Roles.Reviewer]);
        var p = await CreateAsync(pi, NewRequest(await CallAsync()));
        var reviewId = await DbAsync(async db =>
        {
            var profile = new Reviewer { ResearcherId = reviewer.ResearcherId, MaxQuota = 5 };
            db.Reviewers.Add(profile);
            await db.SaveChangesAsync();
            var review = new Review { ProposalId = p.ProposalId, ReviewerId = profile.ReviewerId, RoundNo = 1, AssignedAt = DateTime.UtcNow };
            db.Reviews.Add(review);
            await db.SaveChangesAsync();
            return review.ReviewId;
        });
        var url = $"{ProposalsUrl}/{p.ProposalId}";

        var before = await reviewer.Client.GetAsync(url);
        await DbAsync(db => db.Reviews.Where(r => r.ReviewId == reviewId)
            .ExecuteUpdateAsync(s => s.SetProperty(r => r.CoiConfirmedAt, DateTime.UtcNow)));
        var after = await reviewer.Client.GetAsync(url);

        await AssertProblemAsync(before, HttpStatusCode.Forbidden, ErrorCodes.ForbiddenResource);
        Assert.Equal(HttpStatusCode.OK, after.StatusCode);
    }

    // ---- list ----

    [Fact]
    public async Task List_filters_sorts_and_pages()
    {
        var pi = await PiAsync();
        var callId = await CallAsync();
        var otherCall = await CallAsync();
        var small = await CreateAsync(pi, NewRequest(callId, personnel: 1m) with { Title = "Alpha list proposal" });
        var big = await CreateAsync(pi, NewRequest(callId, personnel: 2m) with { Title = "Beta list proposal", ResearchField = "HUMANITIES" });
        var elsewhere = await CreateAsync(pi, NewRequest(otherCall, personnel: 3m) with { Title = "Gamma list proposal" });
        await SubmitAsync(pi, big.ProposalId);
        var today = VietnamToday.ToString("yyyy-MM-dd");

        async Task<int[]> IdsAsync(string query) =>
            (await pi.Client.GetFromJsonAsync<PagedResult<ProposalSummaryResponse>>($"{ProposalsUrl}?{query}"))!
            .Items.Select(x => x.ProposalId).ToArray();

        Assert.Equal([small.ProposalId, big.ProposalId, elsewhere.ProposalId], await IdsAsync("sortBy=requestedBudget"));
        Assert.Equal([elsewhere.ProposalId, big.ProposalId, small.ProposalId], await IdsAsync("sortBy=title&sortDir=desc"));
        Assert.Equal([big.ProposalId], await IdsAsync("status=SUBMITTED"));
        Assert.Equal([big.ProposalId], await IdsAsync("researchField=HUMANITIES"));
        Assert.Equal([elsewhere.ProposalId], await IdsAsync($"callId={otherCall}"));
        Assert.Equal(3, (await IdsAsync($"orgId={pi.OrgId}")).Length);
        Assert.Empty(await IdsAsync("orgId=999999"));
        Assert.Equal([big.ProposalId], await IdsAsync($"from={today}&to={today}"));
        Assert.Empty(await IdsAsync($"to={VietnamToday.AddDays(-1):yyyy-MM-dd}"));
        Assert.Equal([small.ProposalId], await IdsAsync("search=Alpha"));
        Assert.Equal([elsewhere.ProposalId], await IdsAsync("pageSize=2&page=2"));

        var row = (await pi.Client.GetFromJsonAsync<PagedResult<ProposalSummaryResponse>>($"{ProposalsUrl}?search=Beta"))!.Items[0];
        Assert.Equal("SUBMITTED", row.Status);
        Assert.StartsWith("Dr ", row.PiName);
    }

    [Theory]
    [InlineData("status=OPEN", "status")]
    [InlineData("researchField=MAGIC", "researchField")]
    [InlineData("sortBy=rowVersion", "sortBy")]
    [InlineData("from=2026-05-02&to=2026-05-01", "to")]
    [InlineData("pageSize=101", "pageSize")]
    public async Task List_with_an_invalid_query_returns_400(string query, string field)
    {
        var ro = await PersonAsync([Roles.ResearchOffice], researcher: false);

        await AssertValidationAsync(await ro.Client.GetAsync($"{ProposalsUrl}?{query}"), field);
    }

    // ---- authorization ----

    [Theory]
    [InlineData(Roles.Reviewer)]
    [InlineData(Roles.ResearchOffice)]
    [InlineData(Roles.Committee)]
    [InlineData(Roles.Researcher)]
    public async Task Role_policies_return_403(string role)
    {
        var person = await PersonAsync([role], researcher: false);
        var client = person.Client;

        // Researchers may create and edit, but never use the PI endpoints.
        if (role != Roles.Researcher)
        {
            Assert.Equal(HttpStatusCode.Forbidden, (await client.PostAsJsonAsync(ProposalsUrl, NewRequest(1))).StatusCode);
        }

        Assert.Equal(HttpStatusCode.Forbidden, (await client.PostAsync($"{ProposalsUrl}/1/submit", null)).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await client.PostAsync($"{ProposalsUrl}/1/cancel", null)).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await client.DeleteAsync($"{ProposalsUrl}/1")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden,
            (await client.PutAsJsonAsync($"{ProposalsUrl}/1/members", new ReplaceMembersRequest([new(1, true)]))).StatusCode);
    }

    [Fact]
    public async Task Anonymous_callers_get_401_and_unknown_ids_404()
    {
        var anonymous = factory.CreateClient();
        var pi = await PiAsync();

        Assert.Equal(HttpStatusCode.Unauthorized, (await anonymous.GetAsync(ProposalsUrl)).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await anonymous.PostAsJsonAsync(ProposalsUrl, NewRequest(1))).StatusCode);
        await AssertProblemAsync(await pi.Client.GetAsync($"{ProposalsUrl}/999999"), HttpStatusCode.NotFound, ErrorCodes.NotFound);
        await AssertProblemAsync(await SubmitAsync(pi, 999999), HttpStatusCode.NotFound, ErrorCodes.NotFound);
        await AssertProblemAsync(await CancelAsync(pi, 999999), HttpStatusCode.NotFound, ErrorCodes.NotFound);
        await AssertProblemAsync(await pi.Client.DeleteAsync($"{ProposalsUrl}/999999"), HttpStatusCode.NotFound, ErrorCodes.NotFound);
    }
}
