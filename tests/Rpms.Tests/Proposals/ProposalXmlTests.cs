using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Xml.Linq;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Rpms.Contracts.Auth;
using Rpms.Contracts.Calls;
using Rpms.Contracts.Proposals;
using Rpms.Contracts.Users;
using Rpms.Domain;
using Rpms.Domain.Enums;
using Rpms.Domain.Organisations;
using Rpms.Domain.Researchers;
using Rpms.Infrastructure.Persistence;
using Rpms.Tests.Infrastructure;

namespace Rpms.Tests.Proposals;

/// <summary>
/// XML import/export (SRS 7.3) with the 3 sample files of the repository, which are fixed test data (TC-15).
/// The class shares one database: call CALL-2026-01, units FIT and FME and the three researchers of the samples.
/// </summary>
public class ProposalXmlTests(RpmsApiFactory factory) : IClassFixture<RpmsApiFactory>
{
    private const string ImportUrl = "/api/v1/proposals/import-xml";
    private const string PiEmail = "an.nguyen@rpms.edu.vn";
    private const string CoEmail1 = "binh.tran@rpms.edu.vn";
    private const string CoEmail2 = "chau.le@rpms.edu.vn";

    private static readonly SemaphoreSlim SeedLock = new(1, 1);
    private static readonly Dictionary<Guid, Seed> Seeds = [];
    private static readonly Guid SeedKey = Guid.NewGuid();

    private sealed record Seed(HttpClient Pi, HttpClient Ro, HttpClient Member, HttpClient Outsider);

    private static DateOnly VietnamToday => DateOnly.FromDateTime(DateTime.UtcNow.AddHours(7));

    private static string Sample(string name)
    {
        var folder = new DirectoryInfo(AppContext.BaseDirectory);
        while (folder is not null && !File.Exists(Path.Combine(folder.FullName, "xml", name)))
        {
            folder = folder.Parent;
        }

        Assert.NotNull(folder);
        return File.ReadAllText(Path.Combine(folder.FullName, "xml", name), Encoding.UTF8);
    }

    private static string Valid() => Sample("proposal_valid_sample.xml");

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

    private async Task<(HttpClient Client, int UserId)> AccountAsync(HttpClient admin, string email, string role)
    {
        var password = $"Aa1{Convert.ToHexString(RandomNumberGenerator.GetBytes(8))}";
        var response = await admin.PostAsJsonAsync("/api/v1/users", new CreateUserRequest(email, password, [role]));
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        var userId = (await response.Content.ReadFromJsonAsync<UserResponse>())!.UserId;
        return (await SignInAsync(email, password), userId);
    }

    private async Task<Seed> SeedAsync()
    {
        await SeedLock.WaitAsync();
        try
        {
            if (Seeds.TryGetValue(SeedKey, out var existing))
            {
                return existing;
            }

            var admin = await SignInAsync(factory.AdminEmail, factory.AdminPassword);
            var pi = await AccountAsync(admin, PiEmail, Roles.PrincipalInvestigator);
            var member = await AccountAsync(admin, CoEmail1, Roles.Researcher);
            var outsider = await AccountAsync(admin, "outsider@rpms.test", Roles.PrincipalInvestigator);
            var ro = await AccountAsync(admin, "office@rpms.test", Roles.ResearchOffice);

            await DbAsync(async db =>
            {
                var fit = new Organisation { Code = "FIT", Name = "Faculty of IT", OrgType = OrgType.Faculty };
                var fme = new Organisation { Code = "FME", Name = "Faculty of Mechanical Engineering", OrgType = OrgType.Faculty };
                db.Organisations.AddRange(fit, fme);
                await db.SaveChangesAsync();
                db.Researchers.AddRange(
                    new Researcher { UserId = pi.UserId, OrgId = fit.OrgId, FullName = "Nguyễn Văn An", Email = PiEmail },
                    new Researcher { UserId = member.UserId, OrgId = fit.OrgId, FullName = "Trần Thị Bình", Email = CoEmail1 },
                    new Researcher { OrgId = fme.OrgId, FullName = "Lê Minh Châu", Email = CoEmail2 },
                    new Researcher { UserId = outsider.UserId, OrgId = fme.OrgId, FullName = "Outsider", Email = "outsider@rpms.test" });
                await db.SaveChangesAsync();
                return 0;
            });

            var created = await ro.Client.PostAsJsonAsync("/api/v1/calls", new CallRequest(
                "CALL-2026-01", "Institutional research call", 2026,
                VietnamToday.AddDays(-10), VietnamToday.AddDays(10), 500_000_000m));
            Assert.Equal(HttpStatusCode.Created, created.StatusCode);
            var callId = (await created.Content.ReadFromJsonAsync<CallDetailResponse>())!.CallId;
            await ro.Client.PutAsJsonAsync($"/api/v1/calls/{callId}/criteria", new ReplaceCriteriaRequest([new("Quality", null, 100m, 10m)]));
            Assert.Equal(HttpStatusCode.OK, (await ro.Client.PatchAsync($"/api/v1/calls/{callId}/publish", null)).StatusCode);

            return Seeds[SeedKey] = new Seed(pi.Client, ro.Client, member.Client, outsider.Client);
        }
        finally
        {
            SeedLock.Release();
        }
    }

    private static Task<HttpResponseMessage> ImportAsync(HttpClient client, string xml, string fileName = "proposal.xml")
    {
        var file = new ByteArrayContent(Encoding.UTF8.GetBytes(xml));
        file.Headers.ContentType = new MediaTypeHeaderValue("application/xml");
        return client.PostAsync(ImportUrl, new MultipartFormDataContent { { file, "file", fileName } });
    }

    private Task<int> CountAsync() => DbAsync(db => db.Proposals.CountAsync());

    private static async Task<JsonElement> ProblemAsync(HttpResponseMessage response, HttpStatusCode status, string errorCode)
    {
        Assert.Equal(status, response.StatusCode);
        var body = JsonDocument.Parse(await response.Content.ReadAsStringAsync()).RootElement;
        Assert.Equal(errorCode, body.GetProperty("errorCode").GetString());
        return body;
    }

    [Fact]
    public async Task A_failed_import_keeps_no_proposal()
    {
        var seed = await SeedAsync();
        var before = await CountAsync();

        var response = await factory.WhileFailingAsync("Workflow_Status_History", "entity_type <> 'PROPOSAL'",
            () => ImportAsync(seed.Pi, Valid()));

        Assert.Equal(HttpStatusCode.InternalServerError, response.StatusCode);
        Assert.Equal(before, await CountAsync());
    }

    /// <summary>TC-15: valid file → 201; the invalid files → 400 with 1 and 3 errors and the proposal count unchanged.</summary>
    [Fact]
    public async Task TC15_the_three_sample_files_behave_as_the_srs_says()
    {
        var seed = await SeedAsync();
        var before = await CountAsync();

        var noPi = await ImportAsync(seed.Pi, Sample("proposal_invalid_no_pi.xml"));
        var badTypes = await ImportAsync(seed.Pi, Sample("proposal_invalid_datatypes.xml"));

        var first = (await ProblemAsync(noPi, HttpStatusCode.BadRequest, ErrorCodes.XmlSchemaInvalid)).GetProperty("errors");
        var second = (await ProblemAsync(badTypes, HttpStatusCode.BadRequest, ErrorCodes.XmlSchemaInvalid)).GetProperty("errors");
        Assert.Equal([7], first.EnumerateArray().Select(e => e.GetProperty("line").GetInt32()));
        Assert.Equal([13, 15, 23], second.EnumerateArray().Select(e => e.GetProperty("line").GetInt32()));
        Assert.All(second.EnumerateArray(), e => Assert.True(e.GetProperty("column").GetInt32() > 0));
        Assert.Equal(before, await CountAsync());

        var valid = await ImportAsync(seed.Pi, Valid());

        Assert.Equal(HttpStatusCode.Created, valid.StatusCode);
        var p = (await valid.Content.ReadFromJsonAsync<ProposalDetailResponse>())!;
        Assert.Equal($"/api/v1/proposals/{p.ProposalId}", valid.Headers.Location!.OriginalString);
        Assert.Equal("DRAFT", p.Status);
        Assert.Equal(450_000_000m, p.RequestedBudget);
        Assert.Equal(18, p.DurationMonths);
        Assert.Equal("FIT", p.OrgCode);
        Assert.Equal([PiEmail, CoEmail1, CoEmail2], p.Members.Select(m => m.Email));
        Assert.True(p.Members[0].IsPi);
        Assert.Equal(4, p.Keywords.Count);
        Assert.Equal(["M1", "M2", "M3"], p.Milestones.Select(m => m.Code));
        Assert.Equal(before + 1, await CountAsync());
        var history = await DbAsync(db => db.WorkflowStatusHistory
            .CountAsync(h => h.EntityType == WorkflowEntityType.Proposal && h.EntityId == p.ProposalId));
        Assert.Equal(1, history);
    }

    [Fact]
    public async Task The_research_office_may_import_for_the_pi()
    {
        var seed = await SeedAsync();

        var response = await ImportAsync(seed.Ro, Valid());

        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
    }

    [Theory]
    [InlineData("<TotalAmount>450000000.00</TotalAmount>", "<TotalAmount>449999999.00</TotalAmount>", ErrorCodes.BudgetExceeded)]
    [InlineData("<TargetMonth>18</TargetMonth>", "<TargetMonth>19</TargetMonth>", ErrorCodes.InvalidDateRange)]
    [InlineData("chau.le@rpms.edu.vn", "nobody@rpms.edu.vn", ErrorCodes.XmlUnknownResearcher)]
    public async Task Business_checks_return_422_and_write_nothing(string search, string replace, string errorCode)
    {
        var seed = await SeedAsync();
        var before = await CountAsync();

        var response = await ImportAsync(seed.Pi, Valid().Replace(search, replace));

        await ProblemAsync(response, HttpStatusCode.UnprocessableEntity, errorCode);
        Assert.Equal(before, await CountAsync());
    }

    [Fact]
    public async Task A_total_above_the_call_maximum_returns_422()
    {
        var seed = await SeedAsync();
        var xml = Valid()
            .Replace("<TotalAmount>450000000.00</TotalAmount>", "<TotalAmount>550000000.00</TotalAmount>")
            .Replace("<Amount>250000000.00</Amount>", "<Amount>350000000.00</Amount>");

        await ProblemAsync(await ImportAsync(seed.Pi, xml), HttpStatusCode.UnprocessableEntity, ErrorCodes.BudgetExceeded);
    }

    [Theory]
    [InlineData("CALL-2026-01", "CALL-2099-99", HttpStatusCode.NotFound, ErrorCodes.NotFound)]
    [InlineData("<OrganisationCode>FME</OrganisationCode>", "<OrganisationCode>XXX</OrganisationCode>", HttpStatusCode.BadRequest, ErrorCodes.Validation)]
    [InlineData("currency=\"VND\"", "currency=\"USD\"", HttpStatusCode.BadRequest, ErrorCodes.Validation)]
    [InlineData("<Category>EQUIPMENT</Category>", "<Category>PERSONNEL</Category>", HttpStatusCode.BadRequest, ErrorCodes.Validation)]
    [InlineData("<Keyword>computer vision</Keyword>", "<Keyword>Deep Learning</Keyword>", HttpStatusCode.BadRequest, ErrorCodes.Validation)]
    public async Task Other_content_problems_are_rejected_and_write_nothing(string search, string replace, HttpStatusCode status, string errorCode)
    {
        var seed = await SeedAsync();
        var before = await CountAsync();

        var response = await ImportAsync(seed.Pi, Valid().Replace(search, replace));

        await ProblemAsync(response, status, errorCode);
        Assert.Equal(before, await CountAsync());
    }

    [Fact]
    public async Task A_pi_who_is_not_the_one_in_the_file_gets_403()
    {
        var seed = await SeedAsync();

        await ProblemAsync(await ImportAsync(seed.Outsider, Valid()), HttpStatusCode.Forbidden, ErrorCodes.NotProjectPi);
    }

    [Fact]
    public async Task A_pi_in_the_file_without_role_pi_returns_422()
    {
        var seed = await SeedAsync();
        var xml = Valid()
            .Replace("<Email>an.nguyen@rpms.edu.vn</Email>", "<Email>TEMP</Email>")
            .Replace("<Email>binh.tran@rpms.edu.vn</Email>", "<Email>an.nguyen@rpms.edu.vn</Email>")
            .Replace("<Email>TEMP</Email>", "<Email>binh.tran@rpms.edu.vn</Email>");

        await ProblemAsync(await ImportAsync(seed.Ro, xml), HttpStatusCode.UnprocessableEntity, ErrorCodes.PiRoleRequired);
    }

    [Theory]
    [InlineData("<?xml version=\"1.0\"?><!DOCTYPE x [<!ENTITY e SYSTEM \"file:///c:/windows/win.ini\">]><x>&e;</x>")]
    [InlineData("<ResearchProposal")]
    [InlineData("<Something xmlns=\"urn:other\"/>")]
    [InlineData("not xml at all")]
    public async Task Dtd_malformed_and_foreign_documents_return_400_schema_invalid(string xml)
    {
        var seed = await SeedAsync();

        var response = await ImportAsync(seed.Pi, xml);

        var body = await ProblemAsync(response, HttpStatusCode.BadRequest, ErrorCodes.XmlSchemaInvalid);
        Assert.NotEmpty(body.GetProperty("errors").EnumerateArray());
        Assert.DoesNotContain("[fonts]", body.ToString(), StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task Import_needs_a_small_xml_file()
    {
        var seed = await SeedAsync();

        var wrongExtension = await ImportAsync(seed.Pi, Valid(), "proposal.txt");
        var tooBig = await ImportAsync(seed.Pi, new string(' ', 1024 * 1024 + 1));
        var noFile = await seed.Pi.PostAsync(ImportUrl, new MultipartFormDataContent { { new StringContent("x"), "other" } });

        await ProblemAsync(wrongExtension, HttpStatusCode.BadRequest, ErrorCodes.Validation);
        await ProblemAsync(tooBig, HttpStatusCode.BadRequest, ErrorCodes.Validation);
        await ProblemAsync(noFile, HttpStatusCode.BadRequest, ErrorCodes.Validation);
    }

    [Fact]
    public async Task Export_returns_xml_that_can_be_imported_again()
    {
        var seed = await SeedAsync();
        var imported = await ImportAsync(seed.Pi, Valid());
        var id = (await imported.Content.ReadFromJsonAsync<ProposalDetailResponse>())!.ProposalId;
        var url = $"/api/v1/proposals/{id}/export-xml";

        var export = await seed.Member.GetAsync(url);

        Assert.Equal(HttpStatusCode.OK, export.StatusCode);
        Assert.Equal("application/xml", export.Content.Headers.ContentType!.MediaType);
        Assert.Equal($"proposal-{id}.xml", export.Content.Headers.ContentDisposition!.FileName);
        var xml = await export.Content.ReadAsStringAsync();
        XNamespace ns = "http://rpms.edu.vn/schema/proposal";
        var root = XDocument.Parse(xml).Root!;
        Assert.Equal("CALL-2026-01", (string)root.Attribute("callCode")!);
        Assert.Equal("450000000.00", root.Element(ns + "Budget")!.Element(ns + "TotalAmount")!.Value);
        Assert.Equal(2, root.Element(ns + "Investigators")!.Elements(ns + "CoInvestigator").Count());
        Assert.Contains("Nguyễn Văn An", xml, StringComparison.Ordinal);
        Assert.Equal(HttpStatusCode.Created, (await ImportAsync(seed.Pi, xml)).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await seed.Ro.GetAsync(url)).StatusCode);
    }

    [Fact]
    public async Task Export_and_import_follow_the_permission_matrix()
    {
        var seed = await SeedAsync();
        var imported = await ImportAsync(seed.Pi, Valid());
        var id = (await imported.Content.ReadFromJsonAsync<ProposalDetailResponse>())!.ProposalId;
        var url = $"/api/v1/proposals/{id}/export-xml";
        var admin = await SignInAsync(factory.AdminEmail, factory.AdminPassword);

        await ProblemAsync(await seed.Outsider.GetAsync(url), HttpStatusCode.Forbidden, ErrorCodes.ForbiddenResource);
        Assert.Equal(HttpStatusCode.Forbidden, (await admin.GetAsync(url)).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await ImportAsync(seed.Member, Valid())).StatusCode); // Researcher may not import
        Assert.Equal(HttpStatusCode.Forbidden, (await ImportAsync(admin, Valid())).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await factory.CreateClient().GetAsync(url)).StatusCode);
        await ProblemAsync(await seed.Ro.GetAsync("/api/v1/proposals/999999/export-xml"), HttpStatusCode.NotFound, ErrorCodes.NotFound);
    }
}
