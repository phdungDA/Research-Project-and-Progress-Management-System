using System.Net;
using System.Net.Http.Json;
using System.Text;
using System.Web;
using Microsoft.EntityFrameworkCore;
using Rpms.Contracts.Common;
using Rpms.Contracts.Deliverables;
using Rpms.Domain;
using Rpms.Domain.Deliverables;
using Rpms.Domain.Enums;
using Rpms.Domain.Proposals;
using Rpms.Infrastructure.Storage;
using Rpms.Tests.Infrastructure;
using Rpms.Tests.Milestones;
using static Rpms.Tests.Reviews.ModuleBWorld;

namespace Rpms.Tests.Deliverables;

/// <summary>
/// Deliverables: SRS 2.2, the 4.4 scope, BR-10 (1)(3) (TC-29 for deliverables, TC-21 for verification) and the
/// 10 minute read link.
/// </summary>
public class DeliverablesEndpointsTests(RpmsApiFactory factory) : IClassFixture<RpmsApiFactory>
{
    private const int TwentyMegabytes = 20 * 1024 * 1024;

    private readonly ProjectWorld _projects = new(factory);

    private static string Url(int projectId) => $"/api/v1/projects/{projectId}/deliverables";

    private static string Url(int deliverableId, string action) => $"/api/v1/deliverables/{deliverableId}/{action}";

    private static MultipartFormDataContent Form(
        string? fileName = "report.pdf", byte[]? bytes = null, string? title = "Interim report",
        string? type = "REPORT", bool? isRequired = true, int? milestoneId = null)
    {
        var form = new MultipartFormDataContent();
        foreach (var (name, value) in new[]
        {
            ("title", title), ("type", type), ("isRequired", isRequired?.ToString()),
            ("milestoneId", milestoneId?.ToString()),
        })
        {
            if (value is not null)
            {
                form.Add(new StringContent(value), name);
            }
        }

        if (fileName is not null)
        {
            form.Add(new ByteArrayContent(bytes ?? Encoding.UTF8.GetBytes("first version")), "file", fileName);
        }

        return form;
    }

    private static async Task<DeliverableResponse> UploadAsync(Account account, int projectId, MultipartFormDataContent form) =>
        await ReadAsync<DeliverableResponse>(
            await account.Client.PostAsync(Url(projectId), form), HttpStatusCode.Created);

    private static Task<HttpResponseMessage> ResubmitAsync(Account account, int id, MultipartFormDataContent form) =>
        account.Client.PutAsync($"/api/v1/deliverables/{id}", form);

    private static Task<HttpResponseMessage> VerifyAsync(Account account, int id, string status, string? reason = null) =>
        account.Client.PatchAsJsonAsync(Url(id, "verify"), new VerifyDeliverableRequest(status, reason));

    private static async Task<DeliverableFileResponse> LinkAsync(Account account, int id) =>
        await ReadAsync<DeliverableFileResponse>(await account.Client.GetAsync(Url(id, "file")));

    private Task<Account> OfficeAsync() => _projects.World.AccountAsync(Roles.ResearchOffice);

    private Task<Deliverable> FindAsync(int id) =>
        _projects.World.DbAsync(db => db.Deliverables.AsNoTracking().SingleAsync(d => d.DeliverableId == id));

    private Task<int> CountAsync(int projectId) =>
        _projects.World.DbAsync(db => db.Deliverables.CountAsync(d => d.ProjectId == projectId));

    private Task<List<string>> HistoryAsync(int id) =>
        _projects.World.HistoryAsync(WorkflowEntityType.Deliverable, id);

    private int StoredFiles(int projectId)
    {
        var folder = Path.Combine(factory.FilesPath, "projects", projectId.ToString());
        return Directory.Exists(folder) ? Directory.GetFiles(folder).Length : 0;
    }

    // ---- upload ----

    [Fact]
    public async Task A_member_uploads_a_file_that_can_be_downloaded()
    {
        var s = await _projects.ProjectAsync();
        var milestoneId = await _projects.MilestoneAsync(s.ProjectId, "M1");

        var response = await s.Member.Client.PostAsync(Url(s.ProjectId), Form(milestoneId: milestoneId));
        var created = await ReadAsync<DeliverableResponse>(response, HttpStatusCode.Created);
        var link = await LinkAsync(s.Pi, created.DeliverableId);
        var download = await factory.CreateClient().GetAsync(link.Url); // anonymous, like a SAS link

        Assert.Equal($"/api/v1/deliverables/{created.DeliverableId}", response.Headers.Location!.ToString());
        Assert.Equal(("SUBMITTED", "REPORT", true, "M1", "report.pdf", s.Member.UserId),
            (created.Status, created.Type, created.IsRequired, created.MilestoneCode, created.OriginalFileName,
                created.SubmittedBy));
        Assert.NotNull(created.SubmittedByName);
        Assert.Equal(["SUBMITTED"], await HistoryAsync(created.DeliverableId));
        Assert.Equal(HttpStatusCode.OK, download.StatusCode);
        Assert.Equal("first version", await download.Content.ReadAsStringAsync());
        Assert.Equal("report.pdf", download.Content.Headers.ContentDisposition!.FileName!.Trim('"'));
    }

    [Theory]
    [InlineData("data.CSV")]
    [InlineData("paper.docx")]
    [InlineData("source.zip")]
    [InlineData(@"C:\Users\someone\final.pdf")]
    public async Task Allowed_types_are_accepted_and_only_the_name_is_kept(string fileName)
    {
        var s = await _projects.ProjectAsync();

        var created = await UploadAsync(s.Pi, s.ProjectId, Form(fileName));

        Assert.Equal(fileName[(fileName.LastIndexOf('\\') + 1)..], created.OriginalFileName);
        var blobName = (await FindAsync(created.DeliverableId)).BlobName;
        Assert.StartsWith($"projects/{s.ProjectId}/", blobName, StringComparison.Ordinal);
        Assert.Equal(Path.GetExtension(fileName).ToLowerInvariant(), Path.GetExtension(blobName));
    }

    [Fact]
    public async Task A_file_of_20_MB_is_accepted_and_one_byte_more_is_400()
    {
        var s = await _projects.ProjectAsync();

        await AssertValidationAsync(
            await s.Pi.Client.PostAsync(Url(s.ProjectId), Form(bytes: new byte[TwentyMegabytes + 1])), "file");
        Assert.Equal(0, await CountAsync(s.ProjectId));
        Assert.Equal(0, StoredFiles(s.ProjectId));

        await UploadAsync(s.Pi, s.ProjectId, Form(bytes: new byte[TwentyMegabytes]));
    }

    [Fact]
    public async Task Malformed_data_is_400_and_stores_nothing()
    {
        var s = await _projects.ProjectAsync();
        var other = await _projects.ProjectAsync();
        var foreignMilestone = await _projects.MilestoneAsync(other.ProjectId, "M1");
        Task<HttpResponseMessage> Post(MultipartFormDataContent form) => s.Pi.Client.PostAsync(Url(s.ProjectId), form);

        await AssertValidationAsync(await Post(Form(fileName: null)), "file");
        await AssertValidationAsync(await Post(Form(bytes: [])), "file");
        await AssertValidationAsync(await Post(Form("tool.exe")), "file");
        await AssertValidationAsync(await Post(Form("report")), "file");
        await AssertValidationAsync(await Post(Form(title: " ")), "title");
        await AssertValidationAsync(await Post(Form(type: "VIDEO")), "type");
        await AssertValidationAsync(await Post(Form(isRequired: null)), "isRequired");
        await AssertValidationAsync(await Post(Form(milestoneId: foreignMilestone)), "milestoneId");
        Assert.Equal(0, await CountAsync(s.ProjectId));
        Assert.Equal(0, StoredFiles(s.ProjectId));
    }

    [Fact]
    public async Task Only_project_members_upload()
    {
        var s = await _projects.ProjectAsync();
        var other = await _projects.ProjectAsync();
        var office = await OfficeAsync();

        await AssertProblemAsync(await other.Pi.Client.PostAsync(Url(s.ProjectId), Form()),
            HttpStatusCode.Forbidden, ErrorCodes.ForbiddenResource);
        foreach (var account in new[] { office, s.Committee })
        {
            Assert.Equal(HttpStatusCode.Forbidden, (await account.Client.PostAsync(Url(s.ProjectId), Form())).StatusCode);
        }

        await AssertProblemAsync(await s.Pi.Client.PostAsync(Url(999_999), Form()),
            HttpStatusCode.NotFound, ErrorCodes.NotFound);
        Assert.Equal(0, await CountAsync(s.ProjectId));
    }

    [Theory] // BR-10 (3); TC-29 for deliverables
    [InlineData(ProjectStatus.Cancelled)]
    [InlineData(ProjectStatus.Evaluated)]
    [InlineData(ProjectStatus.Closed)]
    public async Task Upload_resubmit_and_verify_need_an_active_project(ProjectStatus status)
    {
        var s = await _projects.ProjectAsync();
        var office = await OfficeAsync();
        var waiting = (await UploadAsync(s.Pi, s.ProjectId, Form())).DeliverableId;
        var rejected = (await UploadAsync(s.Pi, s.ProjectId, Form())).DeliverableId;
        Assert.Equal(HttpStatusCode.OK, (await VerifyAsync(office, rejected, "REJECTED", "Incomplete")).StatusCode);
        await _projects.World.DbAsync(db => db.Projects.Where(p => p.ProjectId == s.ProjectId)
            .ExecuteUpdateAsync(u => u.SetProperty(p => p.Status, status)));

        foreach (var response in new[]
        {
            await s.Pi.Client.PostAsync(Url(s.ProjectId), Form()),
            await ResubmitAsync(s.Pi, rejected, Form(isRequired: null)),
            await VerifyAsync(office, waiting, "VERIFIED"),
        })
        {
            await AssertProblemAsync(response, HttpStatusCode.Conflict, ErrorCodes.InvalidStateTransition);
        }

        Assert.Equal(2, StoredFiles(s.ProjectId));
        Assert.Equal(HttpStatusCode.OK, (await s.Pi.Client.GetAsync(Url(waiting, "file"))).StatusCode);
    }

    [Fact]
    public async Task Nothing_is_kept_when_the_history_cannot_be_written()
    {
        var s = await _projects.ProjectAsync();

        var response = await factory.WhileFailingAsync("Workflow_Status_History", "[entity_type] <> 'DELIVERABLE'",
            () => s.Pi.Client.PostAsync(Url(s.ProjectId), Form()));

        Assert.Equal(HttpStatusCode.InternalServerError, response.StatusCode);
        Assert.Equal(0, await CountAsync(s.ProjectId));
        Assert.Equal(0, StoredFiles(s.ProjectId));
    }

    // ---- verify and resubmit ----

    [Fact]
    public async Task Office_rejects_with_a_reason_and_a_member_resubmits()
    {
        var s = await _projects.ProjectAsync();
        var office = await OfficeAsync();
        var id = (await UploadAsync(s.Pi, s.ProjectId, Form())).DeliverableId;
        var oldLink = (await LinkAsync(s.Pi, id)).Url;

        await AssertValidationAsync(await VerifyAsync(office, id, "REJECTED"), "reason");
        await AssertValidationAsync(await VerifyAsync(office, id, "SUBMITTED"), "status");
        var rejected = await ReadAsync<DeliverableResponse>(
            await VerifyAsync(office, id, "REJECTED", " Appendix missing "));
        Assert.Equal(("REJECTED", "Appendix missing", office.UserId),
            (rejected.Status, rejected.RejectReason, rejected.VerifiedBy));

        var again = await ReadAsync<DeliverableResponse>(await ResubmitAsync(s.Member, id,
            Form("fixed.docx", Encoding.UTF8.GetBytes("second version"), "Final report", "PAPER", isRequired: null)));
        Assert.Equal(("SUBMITTED", "Final report", "PAPER", "fixed.docx", s.Member.UserId),
            (again.Status, again.Title, again.Type, again.OriginalFileName, again.SubmittedBy));
        Assert.Equal((true, null, null, null), (again.IsRequired, again.RejectReason, again.VerifiedBy, again.VerifiedAt));
        Assert.Equal(["SUBMITTED", "REJECTED", "SUBMITTED"], await HistoryAsync(id));

        var anonymous = factory.CreateClient();
        Assert.Equal("second version", await anonymous.GetStringAsync((await LinkAsync(s.Pi, id)).Url));
        Assert.Equal(HttpStatusCode.NotFound, (await anonymous.GetAsync(oldLink)).StatusCode);
        Assert.Equal(1, StoredFiles(s.ProjectId));

        var verified = await ReadAsync<DeliverableResponse>(await VerifyAsync(office, id, "VERIFIED"));
        Assert.Equal("VERIFIED", verified.Status);
        Assert.NotNull(verified.VerifiedAt);
    }

    [Fact]
    public async Task Resubmit_and_verify_follow_the_status_and_the_role()
    {
        var s = await _projects.ProjectAsync();
        var other = await _projects.ProjectAsync();
        var office = await OfficeAsync();
        var id = (await UploadAsync(s.Pi, s.ProjectId, Form())).DeliverableId;
        var replacement = () => Form(isRequired: null);

        await AssertProblemAsync(await ResubmitAsync(s.Pi, id, replacement()), // not rejected
            HttpStatusCode.Conflict, ErrorCodes.InvalidStateTransition);
        foreach (var account in new[] { s.Pi, s.Member, s.Committee })
        {
            Assert.Equal(HttpStatusCode.Forbidden, (await VerifyAsync(account, id, "VERIFIED")).StatusCode);
        }

        Assert.Equal(HttpStatusCode.OK, (await VerifyAsync(office, id, "VERIFIED")).StatusCode);
        await AssertProblemAsync(await VerifyAsync(office, id, "REJECTED", "Too late"),
            HttpStatusCode.Conflict, ErrorCodes.InvalidStateTransition);
        await AssertProblemAsync(await ResubmitAsync(s.Pi, id, replacement()),
            HttpStatusCode.Conflict, ErrorCodes.InvalidStateTransition);
        await AssertProblemAsync(await ResubmitAsync(other.Pi, id, replacement()),
            HttpStatusCode.Forbidden, ErrorCodes.ForbiddenResource);
        await AssertProblemAsync(await VerifyAsync(office, 999_999, "VERIFIED"),
            HttpStatusCode.NotFound, ErrorCodes.NotFound);
        Assert.Equal(1, StoredFiles(s.ProjectId));
    }

    [Fact]
    public async Task Office_member_of_the_project_cannot_verify() // TC-21, applied to deliverables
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
        var id = (await UploadAsync(s.Pi, s.ProjectId, Form())).DeliverableId;

        await AssertProblemAsync(await VerifyAsync(office, id, "VERIFIED"),
            HttpStatusCode.Forbidden, ErrorCodes.ForbiddenResource);
        Assert.Equal(DeliverableStatus.Submitted, (await FindAsync(id)).Status);
    }

    // ---- download link ----

    [Fact]
    public async Task The_link_reads_for_exactly_10_minutes()
    {
        var s = await _projects.ProjectAsync();
        var id = (await UploadAsync(s.Pi, s.ProjectId, Form())).DeliverableId;
        var anonymous = factory.CreateClient();
        var now = new DateTimeOffset(DateTime.UtcNow.Date.AddHours(DateTime.UtcNow.Hour), TimeSpan.Zero);
        try
        {
            now = DateTimeOffset.FromUnixTimeSeconds(DateTimeOffset.UtcNow.ToUnixTimeSeconds());
            factory.Clock.Now = now;
            var link = await LinkAsync(s.Pi, id);

            Assert.Equal(now.AddMinutes(10).UtcDateTime, link.ExpiresAt);
            var tampered = link.Url.Replace(
                HttpUtility.ParseQueryString(new Uri(link.Url).Query)["expires"]!,
                now.AddHours(1).ToUnixTimeSeconds().ToString(), StringComparison.Ordinal);
            Assert.Equal(HttpStatusCode.NotFound, (await anonymous.GetAsync(tampered)).StatusCode);
            factory.Clock.Now = now.AddMinutes(10).AddSeconds(-1);
            Assert.Equal(HttpStatusCode.OK, (await anonymous.GetAsync(link.Url)).StatusCode);
            factory.Clock.Now = now.AddMinutes(10);
            Assert.Equal(HttpStatusCode.NotFound, (await anonymous.GetAsync(link.Url)).StatusCode);
        }
        finally
        {
            factory.Clock.Now = null;
        }
    }

    [Fact]
    public async Task Download_and_list_follow_the_scope_of_the_matrix()
    {
        var s = await _projects.ProjectAsync();
        var other = await _projects.ProjectAsync();
        var office = await OfficeAsync();
        var admin = await _projects.World.AccountAsync(Roles.Admin);
        var reviewer = await _projects.World.ReviewerAsync(await _projects.World.UnitAsync());
        var id = (await UploadAsync(s.Pi, s.ProjectId, Form())).DeliverableId;

        foreach (var url in new[] { Url(id, "file"), Url(s.ProjectId) })
        {
            foreach (var account in new[] { s.Pi, s.Member, s.Committee, office, admin })
            {
                Assert.Equal(HttpStatusCode.OK, (await account.Client.GetAsync(url)).StatusCode);
            }

            foreach (var account in new[] { other.Pi, other.Member, other.Committee })
            {
                await AssertProblemAsync(await account.Client.GetAsync(url),
                    HttpStatusCode.Forbidden, ErrorCodes.ForbiddenResource);
            }

            Assert.Equal(HttpStatusCode.Forbidden, (await reviewer.Client.GetAsync(url)).StatusCode);
            Assert.Equal(HttpStatusCode.Unauthorized, (await factory.CreateClient().GetAsync(url)).StatusCode);
        }

        await AssertProblemAsync(await office.Client.GetAsync(Url(999_999, "file")),
            HttpStatusCode.NotFound, ErrorCodes.NotFound);
    }

    [Fact]
    public async Task List_filters_sorts_and_pages()
    {
        var s = await _projects.ProjectAsync();
        var milestoneId = await _projects.MilestoneAsync(s.ProjectId, "M1");
        var office = await OfficeAsync();
        var survey = await UploadAsync(s.Pi, s.ProjectId, Form("survey.csv", title: "Survey data", type: "DATASET"));
        await UploadAsync(s.Pi, s.ProjectId, Form("report.pdf", title: "Annual report", milestoneId: milestoneId));
        await UploadAsync(s.Pi, s.ProjectId, Form("code.zip", title: "Prototype", type: "SOFTWARE"));
        Assert.Equal(HttpStatusCode.OK, (await VerifyAsync(office, survey.DeliverableId, "VERIFIED")).StatusCode);

        async Task<List<string>> TitlesAsync(string query) =>
            (await ReadAsync<PagedResult<DeliverableResponse>>(await s.Pi.Client.GetAsync($"{Url(s.ProjectId)}{query}")))
            .Items.Select(d => d.Title).ToList();

        Assert.Equal(["Survey data", "Annual report", "Prototype"], await TitlesAsync(""));
        Assert.Equal(["Annual report", "Prototype", "Survey data"], await TitlesAsync("?sortBy=title"));
        Assert.Equal(["Survey data"], await TitlesAsync("?status=VERIFIED"));
        Assert.Equal(["Prototype"], await TitlesAsync("?type=software"));
        Assert.Equal(["Annual report"], await TitlesAsync($"?milestoneId={milestoneId}"));
        Assert.Equal(["Survey data"], await TitlesAsync("?search=survey.csv"));

        var page = await ReadAsync<PagedResult<DeliverableResponse>>(
            await s.Pi.Client.GetAsync($"{Url(s.ProjectId)}?page=2&pageSize=2"));
        Assert.Equal((3, 2, "Prototype"), (page.TotalCount, page.TotalPages, Assert.Single(page.Items).Title));

        await AssertValidationAsync(await s.Pi.Client.GetAsync($"{Url(s.ProjectId)}?status=DRAFT"), "status");
        await AssertValidationAsync(await s.Pi.Client.GetAsync($"{Url(s.ProjectId)}?sortBy=blobName"), "sortBy");
    }
}
