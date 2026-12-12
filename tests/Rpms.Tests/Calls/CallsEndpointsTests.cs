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
using Rpms.Contracts.Researchers;
using Rpms.Contracts.Users;
using Rpms.Domain;
using Rpms.Domain.Enums;
using Rpms.Domain.Organisations;
using Rpms.Domain.Researchers;
using Rpms.Infrastructure.Persistence;
using Rpms.Tests.Infrastructure;

namespace Rpms.Tests.Calls;

/// <summary>Calls, criteria and committee (SRS 7.2, 2.2, BR-04, BR-06; TC-02, TC-03, TC-31).</summary>
public class CallsEndpointsTests(RpmsApiFactory factory) : IClassFixture<RpmsApiFactory>
{
    private const string CallsUrl = "/api/v1/calls";

    private static string NewPassword() => $"Aa1{Convert.ToHexString(RandomNumberGenerator.GetBytes(8))}";

    private static string NewCode() => $"CALL-{Guid.NewGuid():N}"[..20].ToUpperInvariant();

    private sealed record Account(int UserId, string Email, string Password);

    private async Task<HttpClient> SignInAsync(string email, string password)
    {
        var client = factory.CreateClient();
        var response = await client.PostAsJsonAsync("/api/v1/auth/login", new LoginRequest(email, password));
        response.EnsureSuccessStatusCode();
        var login = (await response.Content.ReadFromJsonAsync<LoginResponse>())!;
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", login.AccessToken);
        return client;
    }

    private Task<HttpClient> AdminAsync() => SignInAsync(factory.AdminEmail, factory.AdminPassword);

    private async Task<Account> CreateAccountAsync(params string[] roles)
    {
        var admin = await AdminAsync();
        var email = $"c-{Guid.NewGuid():N}@rpms.test";
        var password = NewPassword();
        var response = await admin.PostAsJsonAsync("/api/v1/users", new CreateUserRequest(email, password, roles));
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        var user = (await response.Content.ReadFromJsonAsync<UserResponse>())!;
        return new Account(user.UserId, email, password);
    }

    private async Task<HttpClient> ClientForAsync(params string[] roles)
    {
        var account = await CreateAccountAsync(roles);
        return await SignInAsync(account.Email, account.Password);
    }

    private static CallRequest ValidRequest(string? code = null) =>
        new(code ?? NewCode(), "Institutional research call", 2026, new DateOnly(2026, 3, 1), new DateOnly(2026, 6, 30), 500_000_000m);

    private static async Task<CallDetailResponse> CreateCallAsync(HttpClient ro, CallRequest? request = null)
    {
        var response = await ro.PostAsJsonAsync(CallsUrl, request ?? ValidRequest());
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        return (await response.Content.ReadFromJsonAsync<CallDetailResponse>())!;
    }

    private static CriterionRequest Criterion(string name, decimal weight) => new(name, null, weight, 10m);

    private static async Task SetCriteriaAsync(HttpClient ro, int callId, params decimal[] weights)
    {
        var response = await ro.PutAsJsonAsync($"{CallsUrl}/{callId}/criteria",
            new ReplaceCriteriaRequest(weights.Select((w, i) => Criterion($"Criterion {i + 1}", w)).ToList()));
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }

    private static async Task<CallDetailResponse> PublishedCallAsync(HttpClient ro)
    {
        var call = await CreateCallAsync(ro);
        await SetCriteriaAsync(ro, call.CallId, 60, 40);
        var response = await ro.PatchAsync($"{CallsUrl}/{call.CallId}/publish", null);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return (await response.Content.ReadFromJsonAsync<CallDetailResponse>())!;
    }

    private async Task<List<(string? From, string To)>> HistoryAsync(int callId)
    {
        await using var scope = factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<RpmsDbContext>();
        var rows = await db.WorkflowStatusHistory
            .Where(h => h.EntityType == WorkflowEntityType.Call && h.EntityId == callId)
            .OrderBy(h => h.HistoryId)
            .ToListAsync();
        return rows.Select(h => (h.FromStatus, h.ToStatus)).ToList();
    }

    [Fact]
    public async Task A_failed_creation_keeps_no_call()
    {
        var ro = await ClientForAsync(Roles.ResearchOffice);
        var request = ValidRequest();

        // The history row is written after the call, in the same transaction.
        var response = await factory.WhileFailingAsync("Workflow_Status_History", "entity_type <> 'CALL'",
            () => ro.PostAsJsonAsync(CallsUrl, request));

        Assert.Equal(HttpStatusCode.InternalServerError, response.StatusCode);
        var list = (await ro.GetFromJsonAsync<PagedResult<CallSummaryResponse>>($"{CallsUrl}?search={request.Code}"))!;
        Assert.Empty(list.Items);
        await CreateCallAsync(ro, request);
    }

    // ---- create / update / delete ----

    [Fact]
    public async Task Create_returns_201_with_a_draft_call_a_location_and_a_history_row()
    {
        var ro = await ClientForAsync(Roles.ResearchOffice);
        var request = ValidRequest();

        var response = await ro.PostAsJsonAsync(CallsUrl, request);

        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        var call = (await response.Content.ReadFromJsonAsync<CallDetailResponse>())!;
        Assert.Equal($"/api/v1/calls/{call.CallId}", response.Headers.Location!.OriginalString);
        Assert.Equal("DRAFT", call.Status);
        Assert.Equal(request.Code, call.Code);
        Assert.Equal(new DateOnly(2026, 3, 1), call.OpenDate);
        Assert.Equal(500_000_000m, call.MaxBudget);
        Assert.Empty(call.Criteria);
        Assert.Equal([(null, "DRAFT")], await HistoryAsync(call.CallId));
    }

    [Fact]
    public async Task Create_with_open_date_not_before_close_date_returns_422_invalid_date_range()
    {
        var ro = await ClientForAsync(Roles.ResearchOffice);

        var response = await ro.PostAsJsonAsync(CallsUrl, ValidRequest() with { OpenDate = new DateOnly(2026, 6, 30), CloseDate = new DateOnly(2026, 6, 30) });

        await AssertProblemAsync(response, HttpStatusCode.UnprocessableEntity, ErrorCodes.InvalidDateRange);
    }

    [Fact]
    public async Task Create_with_a_duplicate_code_returns_400_on_the_code_field()
    {
        var ro = await ClientForAsync(Roles.ResearchOffice);
        var first = await CreateCallAsync(ro);

        var response = await ro.PostAsJsonAsync(CallsUrl, ValidRequest(first.Code));

        await AssertValidationAsync(response, "code");
    }

    [Fact]
    public async Task Create_with_invalid_fields_returns_400_with_per_field_errors()
    {
        var ro = await ClientForAsync(Roles.ResearchOffice);

        var response = await ro.PostAsJsonAsync(CallsUrl, new { code = "bad code!", title = "", fiscalYear = 1900, openDate = "2026-03-01", closeDate = "2026-06-30", maxBudget = 0 });

        await AssertValidationAsync(response, "code", "title", "fiscalYear", "maxBudget");
    }

    [Fact]
    public async Task Create_with_missing_dates_returns_400()
    {
        var ro = await ClientForAsync(Roles.ResearchOffice);

        var response = await ro.PostAsJsonAsync(CallsUrl, new { code = NewCode(), title = "x", fiscalYear = 2026, maxBudget = 100 });

        await AssertValidationAsync(response, "openDate", "closeDate");
    }

    [Fact]
    public async Task Update_changes_a_draft_call_and_rejects_a_published_one_with_409()
    {
        var ro = await ClientForAsync(Roles.ResearchOffice);
        var draft = await CreateCallAsync(ro);
        var changed = ValidRequest(draft.Code) with { Title = "Renamed", MaxBudget = 750_000_000m };

        var ok = await ro.PutAsJsonAsync($"{CallsUrl}/{draft.CallId}", changed);
        var published = await PublishedCallAsync(ro);
        var conflict = await ro.PutAsJsonAsync($"{CallsUrl}/{published.CallId}", ValidRequest(published.Code));

        Assert.Equal(HttpStatusCode.OK, ok.StatusCode);
        var updated = (await ok.Content.ReadFromJsonAsync<CallDetailResponse>())!;
        Assert.Equal("Renamed", updated.Title);
        Assert.Equal(750_000_000m, updated.MaxBudget);
        await AssertProblemAsync(conflict, HttpStatusCode.Conflict, ErrorCodes.InvalidStateTransition);
    }

    [Fact]
    public async Task Update_cannot_take_the_code_of_another_call()
    {
        var ro = await ClientForAsync(Roles.ResearchOffice);
        var a = await CreateCallAsync(ro);
        var b = await CreateCallAsync(ro);

        var response = await ro.PutAsJsonAsync($"{CallsUrl}/{b.CallId}", ValidRequest(a.Code));
        var sameCode = await ro.PutAsJsonAsync($"{CallsUrl}/{b.CallId}", ValidRequest(b.Code));

        await AssertValidationAsync(response, "code");
        Assert.Equal(HttpStatusCode.OK, sameCode.StatusCode);
    }

    [Fact]
    public async Task Delete_removes_a_draft_call_with_its_criteria_and_returns_204()
    {
        var ro = await ClientForAsync(Roles.ResearchOffice);
        var call = await CreateCallAsync(ro);
        await SetCriteriaAsync(ro, call.CallId, 50, 50);

        var response = await ro.DeleteAsync($"{CallsUrl}/{call.CallId}");

        Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await ro.GetAsync($"{CallsUrl}/{call.CallId}")).StatusCode);
        await using var scope = factory.Services.CreateAsyncScope();
        Assert.False(await scope.ServiceProvider.GetRequiredService<RpmsDbContext>().Criteria.AnyAsync(c => c.CallId == call.CallId));
    }

    /// <summary>TC-31 (call part): DELETE on a PUBLISHED call → 409 ERR_INVALID_STATE_TRANSITION.</summary>
    [Fact]
    public async Task TC31_delete_of_a_published_call_returns_409()
    {
        var ro = await ClientForAsync(Roles.ResearchOffice);
        var call = await PublishedCallAsync(ro);

        var response = await ro.DeleteAsync($"{CallsUrl}/{call.CallId}");

        await AssertProblemAsync(response, HttpStatusCode.Conflict, ErrorCodes.InvalidStateTransition);
    }

    [Fact]
    public async Task Unknown_call_returns_404_on_every_id_endpoint()
    {
        var ro = await ClientForAsync(Roles.ResearchOffice);
        const string id = "999999";

        await AssertProblemAsync(await ro.GetAsync($"{CallsUrl}/{id}"), HttpStatusCode.NotFound, ErrorCodes.NotFound);
        await AssertProblemAsync(await ro.PutAsJsonAsync($"{CallsUrl}/{id}", ValidRequest()), HttpStatusCode.NotFound, ErrorCodes.NotFound);
        await AssertProblemAsync(await ro.DeleteAsync($"{CallsUrl}/{id}"), HttpStatusCode.NotFound, ErrorCodes.NotFound);
        await AssertProblemAsync(await ro.PutAsJsonAsync($"{CallsUrl}/{id}/criteria", new ReplaceCriteriaRequest([])), HttpStatusCode.NotFound, ErrorCodes.NotFound);
        await AssertProblemAsync(await ro.PutAsJsonAsync($"{CallsUrl}/{id}/committee", new ReplaceCommitteeRequest([])), HttpStatusCode.NotFound, ErrorCodes.NotFound);
        await AssertProblemAsync(await ro.PatchAsync($"{CallsUrl}/{id}/publish", null), HttpStatusCode.NotFound, ErrorCodes.NotFound);
        await AssertProblemAsync(await ro.PatchAsync($"{CallsUrl}/{id}/close", null), HttpStatusCode.NotFound, ErrorCodes.NotFound);
    }

    // ---- criteria and publishing (BR-06) ----

    [Fact]
    public async Task Replace_criteria_replaces_the_list_and_reports_the_weight_total()
    {
        var ro = await ClientForAsync(Roles.ResearchOffice);
        var call = await CreateCallAsync(ro);
        await SetCriteriaAsync(ro, call.CallId, 30, 30, 30);

        var response = await ro.PutAsJsonAsync($"{CallsUrl}/{call.CallId}/criteria",
            new ReplaceCriteriaRequest([new("Novelty", "Originality", 40.5m, 10m), Criterion("Feasibility", 30m)]));

        var detail = (await response.Content.ReadFromJsonAsync<CallDetailResponse>())!;
        Assert.Equal(["Novelty", "Feasibility"], detail.Criteria.Select(c => c.Name));
        Assert.Equal(70.5m, detail.WeightTotal);
        Assert.Equal("Originality", detail.Criteria[0].Description);
    }

    [Fact]
    public async Task Replace_criteria_with_invalid_items_returns_400_and_on_a_published_call_409()
    {
        var ro = await ClientForAsync(Roles.ResearchOffice);
        var draft = await CreateCallAsync(ro);
        var published = await PublishedCallAsync(ro);

        var bad = await ro.PutAsJsonAsync($"{CallsUrl}/{draft.CallId}/criteria",
            new ReplaceCriteriaRequest([new("", null, 0m, 10m), new("x", null, 150m, 0m)]));
        var locked = await ro.PutAsJsonAsync($"{CallsUrl}/{published.CallId}/criteria", new ReplaceCriteriaRequest([Criterion("x", 100m)]));

        await AssertValidationAsync(bad, "criteria[0].name", "criteria[0].weightPercent", "criteria[1].weightPercent", "criteria[1].maxScore");
        await AssertProblemAsync(locked, HttpStatusCode.Conflict, ErrorCodes.InvalidStateTransition);
    }

    /// <summary>TC-03: publishing a call whose weights sum to 90% → 422 ERR_CRITERION_WEIGHT_SUM; the call stays DRAFT.</summary>
    [Fact]
    public async Task TC03_publish_with_weights_summing_to_90_returns_422_and_the_call_stays_draft()
    {
        var ro = await ClientForAsync(Roles.ResearchOffice);
        var call = await CreateCallAsync(ro);
        await SetCriteriaAsync(ro, call.CallId, 50, 40);

        var response = await ro.PatchAsync($"{CallsUrl}/{call.CallId}/publish", null);

        await AssertProblemAsync(response, HttpStatusCode.UnprocessableEntity, ErrorCodes.CriterionWeightSum);
        var after = (await ro.GetFromJsonAsync<CallDetailResponse>($"{CallsUrl}/{call.CallId}"))!;
        Assert.Equal("DRAFT", after.Status);
        Assert.Equal([(null, "DRAFT")], await HistoryAsync(call.CallId));
    }

    [Fact]
    public async Task Publish_without_criteria_or_with_weights_over_100_returns_422()
    {
        var ro = await ClientForAsync(Roles.ResearchOffice);
        var empty = await CreateCallAsync(ro);
        var over = await CreateCallAsync(ro);
        await SetCriteriaAsync(ro, over.CallId, 60, 50);

        await AssertProblemAsync(await ro.PatchAsync($"{CallsUrl}/{empty.CallId}/publish", null), HttpStatusCode.UnprocessableEntity, ErrorCodes.CriterionWeightSum);
        await AssertProblemAsync(await ro.PatchAsync($"{CallsUrl}/{over.CallId}/publish", null), HttpStatusCode.UnprocessableEntity, ErrorCodes.CriterionWeightSum);
    }

    [Fact]
    public async Task Publish_with_weights_summing_to_exactly_100_publishes_and_records_history_once()
    {
        var ro = await ClientForAsync(Roles.ResearchOffice);
        var call = await CreateCallAsync(ro);
        await SetCriteriaAsync(ro, call.CallId, 33.33m, 33.33m, 33.34m);

        var response = await ro.PatchAsync($"{CallsUrl}/{call.CallId}/publish", null);
        var again = await ro.PatchAsync($"{CallsUrl}/{call.CallId}/publish", null);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal("PUBLISHED", (await response.Content.ReadFromJsonAsync<CallDetailResponse>())!.Status);
        await AssertProblemAsync(again, HttpStatusCode.Conflict, ErrorCodes.InvalidStateTransition);
        Assert.Equal([(null, "DRAFT"), ("DRAFT", "PUBLISHED")], await HistoryAsync(call.CallId));
    }

    // ---- close ----

    [Fact]
    public async Task Close_moves_published_to_closed_only_once_and_never_from_draft()
    {
        var ro = await ClientForAsync(Roles.ResearchOffice);
        var draft = await CreateCallAsync(ro);
        var published = await PublishedCallAsync(ro);

        var fromDraft = await ro.PatchAsync($"{CallsUrl}/{draft.CallId}/close", null);
        var closed = await ro.PatchAsync($"{CallsUrl}/{published.CallId}/close", null);
        var twice = await ro.PatchAsync($"{CallsUrl}/{published.CallId}/close", null);

        await AssertProblemAsync(fromDraft, HttpStatusCode.Conflict, ErrorCodes.InvalidStateTransition);
        Assert.Equal("CLOSED", (await closed.Content.ReadFromJsonAsync<CallDetailResponse>())!.Status);
        await AssertProblemAsync(twice, HttpStatusCode.Conflict, ErrorCodes.InvalidStateTransition);
        Assert.Equal([(null, "DRAFT"), ("DRAFT", "PUBLISHED"), ("PUBLISHED", "CLOSED")], await HistoryAsync(published.CallId));
    }

    // ---- committee ----

    [Fact]
    public async Task Committee_can_be_replaced_while_draft_and_published_and_shows_researcher_names()
    {
        var ro = await ClientForAsync(Roles.ResearchOffice);
        var com1 = await CreateAccountAsync(Roles.Committee);
        var com2 = await CreateAccountAsync(Roles.Committee);
        var com3 = await CreateAccountAsync(Roles.Committee);
        await LinkResearcherAsync(com1.UserId, "Prof. One");
        var call = await PublishedCallAsync(ro);

        var first = await ro.PutAsJsonAsync($"{CallsUrl}/{call.CallId}/committee", new ReplaceCommitteeRequest([com1.UserId, com2.UserId]));
        var second = await ro.PutAsJsonAsync($"{CallsUrl}/{call.CallId}/committee", new ReplaceCommitteeRequest([com2.UserId, com3.UserId]));

        var firstDetail = (await first.Content.ReadFromJsonAsync<CallDetailResponse>())!;
        var secondDetail = (await second.Content.ReadFromJsonAsync<CallDetailResponse>())!;
        Assert.Equal([com1.UserId, com2.UserId], firstDetail.Committee.Select(m => m.UserId));
        Assert.Equal("Prof. One", firstDetail.Committee[0].FullName);
        Assert.Null(firstDetail.Committee[1].FullName);
        Assert.Equal([com2.UserId, com3.UserId], secondDetail.Committee.Select(m => m.UserId));
    }

    [Fact]
    public async Task Committee_rejects_accounts_without_role_com_unknown_ids_and_duplicates_with_400()
    {
        var ro = await ClientForAsync(Roles.ResearchOffice);
        var researcher = await CreateAccountAsync(Roles.Researcher);
        var call = await CreateCallAsync(ro);

        var notCommittee = await ro.PutAsJsonAsync($"{CallsUrl}/{call.CallId}/committee", new ReplaceCommitteeRequest([researcher.UserId]));
        var unknown = await ro.PutAsJsonAsync($"{CallsUrl}/{call.CallId}/committee", new ReplaceCommitteeRequest([999999]));
        var duplicate = await ro.PutAsJsonAsync($"{CallsUrl}/{call.CallId}/committee", new ReplaceCommitteeRequest([5, 5]));

        await AssertValidationAsync(notCommittee, "userIds");
        await AssertValidationAsync(unknown, "userIds");
        await AssertValidationAsync(duplicate, "userIds");
    }

    [Fact]
    public async Task The_office_lists_only_researchers_whose_account_holds_role_com()
    {
        var ro = await ClientForAsync(Roles.ResearchOffice);
        var tag = Guid.NewGuid().ToString("N")[..8];
        var committee = await CreateAccountAsync(Roles.Committee, Roles.Reviewer);
        var researcher = await CreateAccountAsync(Roles.Researcher);
        await LinkResearcherAsync(committee.UserId, $"Committee {tag}");
        await LinkResearcherAsync(researcher.UserId, $"Researcher {tag}");

        var all = (await ro.GetFromJsonAsync<PagedResult<ResearcherResponse>>($"/api/v1/researchers?search={tag}"))!;
        var com = (await ro.GetFromJsonAsync<PagedResult<ResearcherResponse>>($"/api/v1/researchers?search={tag}&role={Roles.Committee}"))!;
        var res = (await ro.GetFromJsonAsync<PagedResult<ResearcherResponse>>($"/api/v1/researchers?search={tag}&role={Roles.Researcher}"))!;
        var bad = await ro.GetAsync("/api/v1/researchers?role=ROLE_X");

        Assert.Equal(2, all.TotalCount);
        Assert.Equal(committee.UserId, Assert.Single(com.Items).UserId);
        Assert.Equal(1, com.TotalCount);
        Assert.Equal(researcher.UserId, Assert.Single(res.Items).UserId);
        await AssertValidationAsync(bad, "role");

        var saved = await ro.PutAsJsonAsync($"{CallsUrl}/{(await CreateCallAsync(ro)).CallId}/committee",
            new ReplaceCommitteeRequest([com.Items[0].UserId!.Value]));
        Assert.Equal(HttpStatusCode.OK, saved.StatusCode);
    }

    [Fact]
    public async Task Committee_of_a_closed_call_cannot_change()
    {
        var ro = await ClientForAsync(Roles.ResearchOffice);
        var call = await PublishedCallAsync(ro);
        await ro.PatchAsync($"{CallsUrl}/{call.CallId}/close", null);

        var response = await ro.PutAsJsonAsync($"{CallsUrl}/{call.CallId}/committee", new ReplaceCommitteeRequest([]));

        await AssertProblemAsync(response, HttpStatusCode.Conflict, ErrorCodes.InvalidStateTransition);
    }

    // ---- scope (SRS 4.4) ----

    [Fact]
    public async Task Researcher_and_pi_see_only_published_and_closed_calls()
    {
        var ro = await ClientForAsync(Roles.ResearchOffice);
        var draft = await CreateCallAsync(ro);
        var published = await PublishedCallAsync(ro);
        var closed = await PublishedCallAsync(ro);
        await ro.PatchAsync($"{CallsUrl}/{closed.CallId}/close", null);

        foreach (var role in new[] { Roles.Researcher, Roles.PrincipalInvestigator })
        {
            var client = await ClientForAsync(role);

            var listed = (await client.GetFromJsonAsync<PagedResult<CallSummaryResponse>>($"{CallsUrl}?pageSize=100"))!;
            var forbidden = await client.GetAsync($"{CallsUrl}/{draft.CallId}");
            var ok = await client.GetAsync($"{CallsUrl}/{published.CallId}");

            Assert.DoesNotContain(listed.Items, c => c.CallId == draft.CallId);
            Assert.Contains(listed.Items, c => c.CallId == published.CallId);
            Assert.Contains(listed.Items, c => c.CallId == closed.CallId);
            await AssertProblemAsync(forbidden, HttpStatusCode.Forbidden, ErrorCodes.ForbiddenResource);
            Assert.Equal(HttpStatusCode.OK, ok.StatusCode);
        }
    }

    [Fact]
    public async Task Committee_member_sees_only_the_calls_they_are_on()
    {
        var ro = await ClientForAsync(Roles.ResearchOffice);
        var member = await CreateAccountAsync(Roles.Committee);
        var own = await CreateCallAsync(ro); // a DRAFT: committee members still read their own calls
        var other = await PublishedCallAsync(ro);
        await ro.PutAsJsonAsync($"{CallsUrl}/{own.CallId}/committee", new ReplaceCommitteeRequest([member.UserId]));
        var com = await SignInAsync(member.Email, member.Password);

        var listed = (await com.GetFromJsonAsync<PagedResult<CallSummaryResponse>>($"{CallsUrl}?pageSize=100"))!;
        var ownResponse = await com.GetAsync($"{CallsUrl}/{own.CallId}");
        var otherResponse = await com.GetAsync($"{CallsUrl}/{other.CallId}");

        Assert.Equal([own.CallId], listed.Items.Select(c => c.CallId));
        Assert.Equal(HttpStatusCode.OK, ownResponse.StatusCode);
        await AssertProblemAsync(otherResponse, HttpStatusCode.Forbidden, ErrorCodes.ForbiddenResource);
    }

    [Fact]
    public async Task Research_office_and_admin_see_every_call()
    {
        var ro = await ClientForAsync(Roles.ResearchOffice);
        var admin = await AdminAsync();
        var draft = await CreateCallAsync(ro);

        foreach (var client in new[] { ro, admin })
        {
            var listed = (await client.GetFromJsonAsync<PagedResult<CallSummaryResponse>>($"{CallsUrl}?pageSize=100"))!;
            Assert.Contains(listed.Items, c => c.CallId == draft.CallId);
            Assert.Equal(HttpStatusCode.OK, (await client.GetAsync($"{CallsUrl}/{draft.CallId}")).StatusCode);
        }
    }

    // ---- list: filters, sorting, paging ----

    [Fact]
    public async Task List_filters_by_status_year_and_search_sorts_and_pages()
    {
        var ro = await ClientForAsync(Roles.ResearchOffice);
        var tag = Guid.NewGuid().ToString("N")[..8].ToUpperInvariant();
        var a = await CreateCallAsync(ro, ValidRequest($"LST-{tag}-A") with { FiscalYear = 2031, MaxBudget = 300m });
        var b = await CreateCallAsync(ro, ValidRequest($"LST-{tag}-B") with { FiscalYear = 2032, MaxBudget = 100m });
        var c = await CreateCallAsync(ro, ValidRequest($"LST-{tag}-C") with { FiscalYear = 2032, MaxBudget = 200m });
        await SetCriteriaAsync(ro, c.CallId, 100);
        await ro.PatchAsync($"{CallsUrl}/{c.CallId}/publish", null);
        string Url(string query) => $"{CallsUrl}?search=LST-{tag}&{query}";

        var all = (await ro.GetFromJsonAsync<PagedResult<CallSummaryResponse>>(Url("sortBy=maxBudget")))!;
        var desc = (await ro.GetFromJsonAsync<PagedResult<CallSummaryResponse>>(Url("sortBy=code&sortDir=desc")))!;
        var published = (await ro.GetFromJsonAsync<PagedResult<CallSummaryResponse>>(Url("status=PUBLISHED")))!;
        var year = (await ro.GetFromJsonAsync<PagedResult<CallSummaryResponse>>(Url("fiscalYear=2032&sortBy=code")))!;
        var page2 = (await ro.GetFromJsonAsync<PagedResult<CallSummaryResponse>>(Url("pageSize=2&page=2&sortBy=code")))!;

        Assert.Equal([b.CallId, c.CallId, a.CallId], all.Items.Select(x => x.CallId));
        Assert.Equal([c.CallId, b.CallId, a.CallId], desc.Items.Select(x => x.CallId));
        Assert.Equal([c.CallId], published.Items.Select(x => x.CallId));
        Assert.Equal("PUBLISHED", published.Items[0].Status);
        Assert.Equal([b.CallId, c.CallId], year.Items.Select(x => x.CallId));
        Assert.Equal([c.CallId], page2.Items.Select(x => x.CallId));
        Assert.Equal(3, page2.TotalCount);
        Assert.Equal(2, page2.TotalPages);
    }

    [Theory]
    [InlineData("status=OPEN", "status")]
    [InlineData("status=DRAFT,CLOSED", "status")]
    [InlineData("status=1", "status")]
    [InlineData("sortBy=password", "sortBy")]
    [InlineData("pageSize=500", "pageSize")]
    [InlineData("fiscalYear=1800", "fiscalYear")]
    public async Task List_with_invalid_query_returns_400(string query, string field)
    {
        var ro = await ClientForAsync(Roles.ResearchOffice);

        await AssertValidationAsync(await ro.GetAsync($"{CallsUrl}?{query}"), field);
    }

    // ---- authorization (SRS 4.4) ----

    /// <summary>TC-02: a Researcher calls POST /calls → 403; the same for every role except the Research Office.</summary>
    [Theory]
    [InlineData(Roles.Researcher)]
    [InlineData(Roles.PrincipalInvestigator)]
    [InlineData(Roles.Reviewer)]
    [InlineData(Roles.Committee)]
    [InlineData(Roles.Admin)]
    public async Task TC02_every_write_endpoint_returns_403_for_roles_other_than_research_office(string role)
    {
        var ro = await ClientForAsync(Roles.ResearchOffice);
        var call = await CreateCallAsync(ro);
        var client = role == Roles.Admin ? await AdminAsync() : await ClientForAsync(role);
        var id = call.CallId;

        Assert.Equal(HttpStatusCode.Forbidden, (await client.PostAsJsonAsync(CallsUrl, ValidRequest())).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await client.PutAsJsonAsync($"{CallsUrl}/{id}", ValidRequest())).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await client.DeleteAsync($"{CallsUrl}/{id}")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await client.PutAsJsonAsync($"{CallsUrl}/{id}/criteria", new ReplaceCriteriaRequest([]))).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await client.PutAsJsonAsync($"{CallsUrl}/{id}/committee", new ReplaceCommitteeRequest([]))).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await client.PatchAsync($"{CallsUrl}/{id}/publish", null)).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await client.PatchAsync($"{CallsUrl}/{id}/close", null)).StatusCode);
    }

    [Fact]
    public async Task A_reviewer_cannot_read_calls_and_anonymous_callers_get_401()
    {
        var reviewer = await ClientForAsync(Roles.Reviewer);
        var anonymous = factory.CreateClient();

        Assert.Equal(HttpStatusCode.Forbidden, (await reviewer.GetAsync(CallsUrl)).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await reviewer.GetAsync($"{CallsUrl}/1")).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await anonymous.GetAsync(CallsUrl)).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await anonymous.PostAsJsonAsync(CallsUrl, ValidRequest())).StatusCode);
    }

    private async Task LinkResearcherAsync(int userId, string fullName)
    {
        await using var scope = factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<RpmsDbContext>();
        var org = new Organisation { Code = $"O-{Guid.NewGuid():N}"[..20], Name = "Unit", OrgType = OrgType.Faculty };
        db.Organisations.Add(org);
        await db.SaveChangesAsync();
        db.Researchers.Add(new Researcher { UserId = userId, OrgId = org.OrgId, FullName = fullName, Email = $"{Guid.NewGuid():N}@rpms.test" });
        await db.SaveChangesAsync();
    }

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
}
