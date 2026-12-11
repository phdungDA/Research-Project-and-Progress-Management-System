using System.Net;
using System.Net.Http.Json;
using Microsoft.EntityFrameworkCore;
using Rpms.Contracts.Common;
using Rpms.Contracts.Milestones;
using Rpms.Domain;
using Rpms.Domain.Deliverables;
using Rpms.Domain.Enums;
using Rpms.Tests.Infrastructure;
using static Rpms.Tests.Milestones.ProjectWorld;
using static Rpms.Tests.Reviews.ModuleBWorld;

namespace Rpms.Tests.Milestones;

/// <summary>Milestones: BR-04 (4), BR-10 (3)(4), SRS 2.2 and the 4.4 scope (TC-12, TC-32, TC-29 for milestones).</summary>
public class MilestonesEndpointsTests(RpmsApiFactory factory) : IClassFixture<RpmsApiFactory>
{
    private readonly ProjectWorld _projects = new(factory);

    private static string List(int projectId) => $"/api/v1/projects/{projectId}/milestones";

    private static string One(int milestoneId) => $"/api/v1/milestones/{milestoneId}";

    private static MilestoneRequest Request(string code = "M1", DateOnly? dueDate = null, string title = "Collect data") =>
        new(code, title, dueDate ?? new DateOnly(2098, 6, 30));

    private static Task<HttpResponseMessage> ProgressAsync(HttpClient client, int milestoneId, int? percent) =>
        client.PatchAsJsonAsync($"{One(milestoneId)}/progress", new MilestoneProgressRequest(percent));

    private Task<int> CountAsync(int projectId) =>
        _projects.World.DbAsync(db => db.Milestones.CountAsync(m => m.ProjectId == projectId));

    [Fact]
    public async Task Pi_creates_milestones_on_the_first_and_last_day_of_the_project()
    {
        var s = await _projects.ProjectAsync();

        var response = await s.Pi.Client.PostAsJsonAsync(List(s.ProjectId), Request("M1", StartDate));
        var created = await ReadAsync<MilestoneResponse>(response, HttpStatusCode.Created);

        Assert.Equal($"/api/v1/milestones/{created.MilestoneId}", response.Headers.Location!.ToString());
        Assert.Equal(("PLANNED", 0, StartDate, true), (created.Status, created.CompletionPct, created.DueDate, created.IsOverdue));
        var last = await ReadAsync<MilestoneResponse>(
            await s.Pi.Client.PostAsJsonAsync(List(s.ProjectId), Request("M2", EndDate)), HttpStatusCode.Created);
        Assert.False(last.IsOverdue);
    }

    [Fact]
    public async Task Due_date_outside_the_project_dates_is_422() // TC-12, BR-04 (4)
    {
        var s = await _projects.ProjectAsync();
        var id = await _projects.MilestoneAsync(s.ProjectId, "M1");

        await AssertProblemAsync(await s.Pi.Client.PostAsJsonAsync(List(s.ProjectId), Request("M2", EndDate.AddDays(1))),
            HttpStatusCode.UnprocessableEntity, ErrorCodes.InvalidDateRange);
        await AssertProblemAsync(await s.Pi.Client.PostAsJsonAsync(List(s.ProjectId), Request("M2", StartDate.AddDays(-1))),
            HttpStatusCode.UnprocessableEntity, ErrorCodes.InvalidDateRange);
        await AssertProblemAsync(await s.Pi.Client.PutAsJsonAsync(One(id), Request("M1", EndDate.AddDays(1))),
            HttpStatusCode.UnprocessableEntity, ErrorCodes.InvalidDateRange);
        Assert.Equal(1, await CountAsync(s.ProjectId));
    }

    [Fact]
    public async Task Malformed_or_duplicate_data_is_400()
    {
        var s = await _projects.ProjectAsync();
        await _projects.MilestoneAsync(s.ProjectId, "M1");
        var second = await _projects.MilestoneAsync(s.ProjectId, "M2");

        await AssertValidationAsync(await s.Pi.Client.PostAsJsonAsync(List(s.ProjectId), Request("m 3")), "code");
        await AssertValidationAsync(await s.Pi.Client.PostAsJsonAsync(List(s.ProjectId), Request("M3", title: " ")), "title");
        await AssertValidationAsync(await s.Pi.Client.PostAsJsonAsync(List(s.ProjectId), Request("M1")), "code");
        await AssertValidationAsync(await s.Pi.Client.PutAsJsonAsync(One(second), Request("M1")), "code");
        await AssertValidationAsync(await ProgressAsync(s.Member.Client, second, 101), "completionPct");
        await AssertValidationAsync(await ProgressAsync(s.Member.Client, second, -1), "completionPct");
        await AssertValidationAsync(await ProgressAsync(s.Member.Client, second, null), "completionPct");
    }

    [Fact]
    public async Task Progress_moves_from_planned_to_in_progress_to_completed()
    {
        var s = await _projects.ProjectAsync();
        var id = await _projects.MilestoneAsync(s.ProjectId, "M1");

        var started = await ReadAsync<MilestoneResponse>(await ProgressAsync(s.Member.Client, id, 40));
        Assert.Equal(("IN_PROGRESS", 40, (DateTime?)null), (started.Status, started.CompletionPct, started.CompletedAt));
        var reset = await ReadAsync<MilestoneResponse>(await ProgressAsync(s.Pi.Client, id, 0));
        Assert.Equal(("IN_PROGRESS", 0), (reset.Status, reset.CompletionPct));
        var done = await ReadAsync<MilestoneResponse>(await ProgressAsync(s.Pi.Client, id, 100));
        Assert.Equal("COMPLETED", done.Status);
        Assert.NotNull(done.CompletedAt);
        var again = await ReadAsync<MilestoneResponse>(await ProgressAsync(s.Pi.Client, id, 100));
        Assert.Equal(done.CompletedAt!.Value, again.CompletedAt!.Value, TimeSpan.FromMilliseconds(1));
    }

    [Fact]
    public async Task Completed_milestone_keeps_its_percentage_and_due_date() // TC-32, BR-10 (4)
    {
        var s = await _projects.ProjectAsync();
        var id = await _projects.MilestoneAsync(s.ProjectId, "M1", 100);

        await AssertProblemAsync(await ProgressAsync(s.Member.Client, id, 80),
            HttpStatusCode.Conflict, ErrorCodes.InvalidStateTransition);
        await AssertProblemAsync(await s.Pi.Client.PutAsJsonAsync(One(id), Request("M1", new DateOnly(2098, 7, 1))),
            HttpStatusCode.Conflict, ErrorCodes.InvalidStateTransition);
        await AssertProblemAsync(await s.Pi.Client.DeleteAsync(One(id)),
            HttpStatusCode.Conflict, ErrorCodes.InvalidStateTransition);
        var renamed = await ReadAsync<MilestoneResponse>(
            await s.Pi.Client.PutAsJsonAsync(One(id), Request("M1", title: "New title")));
        Assert.Equal(("New title", 100, "COMPLETED"), (renamed.Title, renamed.CompletionPct, renamed.Status));
    }

    [Fact]
    public async Task Delete_is_allowed_only_without_deliverables()
    {
        var s = await _projects.ProjectAsync();
        var free = await _projects.MilestoneAsync(s.ProjectId, "M1", 50);
        var used = await _projects.MilestoneAsync(s.ProjectId, "M2");
        await _projects.World.DbAsync(db =>
        {
            db.Deliverables.Add(new Deliverable
            {
                ProjectId = s.ProjectId, MilestoneId = used, Title = "Report", Type = DeliverableType.Report,
                BlobName = "blob", OriginalFileName = "report.pdf", SubmittedBy = s.Pi.UserId, SubmittedAt = DateTime.UtcNow,
            });
            return db.SaveChangesAsync();
        });

        Assert.Equal(HttpStatusCode.NoContent, (await s.Pi.Client.DeleteAsync(One(free))).StatusCode);
        await AssertProblemAsync(await s.Pi.Client.DeleteAsync(One(used)),
            HttpStatusCode.Conflict, ErrorCodes.InvalidStateTransition);
        Assert.Null(await _projects.FindMilestoneAsync(free));
        Assert.NotNull(await _projects.FindMilestoneAsync(used));
    }

    [Theory] // BR-10 (3); TC-29 for milestones
    [InlineData(ProjectStatus.Cancelled)]
    [InlineData(ProjectStatus.Evaluated)]
    [InlineData(ProjectStatus.Closed)]
    public async Task Nothing_changes_unless_the_project_is_active(ProjectStatus status)
    {
        var s = await _projects.ProjectAsync(status);
        var id = await _projects.MilestoneAsync(s.ProjectId, "M1");

        foreach (var response in new[]
                 {
                     await s.Pi.Client.PostAsJsonAsync(List(s.ProjectId), Request("M2")),
                     await s.Pi.Client.PutAsJsonAsync(One(id), Request("M1", title: "Changed")),
                     await ProgressAsync(s.Member.Client, id, 10),
                     await s.Pi.Client.DeleteAsync(One(id)),
                 })
        {
            await AssertProblemAsync(response, HttpStatusCode.Conflict, ErrorCodes.InvalidStateTransition);
        }

        Assert.Equal(HttpStatusCode.OK, (await s.Pi.Client.GetAsync(List(s.ProjectId))).StatusCode);
        Assert.Equal(0, (await _projects.FindMilestoneAsync(id))!.CompletionPct);
    }

    [Fact]
    public async Task List_filters_searches_sorts_and_pages()
    {
        var s = await _projects.ProjectAsync();
        await _projects.MilestoneAsync(s.ProjectId, "M1", 100, new DateOnly(2025, 3, 1));
        await _projects.MilestoneAsync(s.ProjectId, "M2", 20, new DateOnly(2025, 4, 1));
        await _projects.MilestoneAsync(s.ProjectId, "M3");

        var page = await ReadAsync<PagedResult<MilestoneResponse>>(
            await s.Member.Client.GetAsync($"{List(s.ProjectId)}?page=2&pageSize=2"));
        Assert.Equal((3, 2, "M3"), (page.TotalCount, page.TotalPages, Assert.Single(page.Items).Code));

        var all = await ReadAsync<PagedResult<MilestoneResponse>>(
            await s.Member.Client.GetAsync($"{List(s.ProjectId)}?sortBy=code&sortDir=desc"));
        Assert.Equal(["M3", "M2", "M1"], all.Items.Select(m => m.Code));
        Assert.Equal([false, true, false], all.Items.Select(m => m.IsOverdue)); // completed is never overdue

        var filtered = await ReadAsync<PagedResult<MilestoneResponse>>(
            await s.Member.Client.GetAsync($"{List(s.ProjectId)}?status=IN_PROGRESS&search=M2"));
        Assert.Equal("M2", Assert.Single(filtered.Items).Code);
        await AssertValidationAsync(await s.Member.Client.GetAsync($"{List(s.ProjectId)}?status=DONE"), "status");
    }

    [Fact]
    public async Task Only_the_roles_and_records_of_the_matrix_are_allowed() // SRS 4.4
    {
        var s = await _projects.ProjectAsync();
        var other = await _projects.ProjectAsync();
        var id = await _projects.MilestoneAsync(s.ProjectId, "M1");
        var office = await _projects.World.AccountAsync(Roles.ResearchOffice);
        var reviewer = await _projects.World.ReviewerAsync(await _projects.World.UnitAsync());
        var admin = await _projects.World.SignInAsync(factory.AdminEmail, factory.AdminPassword);

        // View: the team, RO, Admin and the committee of the call.
        foreach (var client in new[] { s.Pi.Client, s.Member.Client, s.Committee.Client, office.Client, admin })
        {
            Assert.Equal(HttpStatusCode.OK, (await client.GetAsync(List(s.ProjectId))).StatusCode);
        }

        await AssertProblemAsync(await other.Member.Client.GetAsync(List(s.ProjectId)),
            HttpStatusCode.Forbidden, ErrorCodes.ForbiddenResource);
        await AssertProblemAsync(await other.Committee.Client.GetAsync(List(s.ProjectId)),
            HttpStatusCode.Forbidden, ErrorCodes.ForbiddenResource);
        Assert.Equal(HttpStatusCode.Forbidden, (await reviewer.Client.GetAsync(List(s.ProjectId))).StatusCode);

        // Plan: the PI of this project only.
        foreach (var response in new[]
                 {
                     await other.Pi.Client.PostAsJsonAsync(List(s.ProjectId), Request("M2")),
                     await other.Pi.Client.PutAsJsonAsync(One(id), Request("M1")),
                     await other.Pi.Client.DeleteAsync(One(id)),
                 })
        {
            await AssertProblemAsync(response, HttpStatusCode.Forbidden, ErrorCodes.NotProjectPi);
        }

        foreach (var client in new[] { s.Member.Client, office.Client, admin, s.Committee.Client })
        {
            Assert.Equal(HttpStatusCode.Forbidden, (await client.PostAsJsonAsync(List(s.ProjectId), Request("M2"))).StatusCode);
            Assert.Equal(HttpStatusCode.Forbidden, (await client.PutAsJsonAsync(One(id), Request("M1"))).StatusCode);
            Assert.Equal(HttpStatusCode.Forbidden, (await client.DeleteAsync(One(id))).StatusCode);
        }

        // Progress: members only.
        await AssertProblemAsync(await ProgressAsync(other.Member.Client, id, 10),
            HttpStatusCode.Forbidden, ErrorCodes.ForbiddenResource);
        foreach (var client in new[] { office.Client, admin, s.Committee.Client })
        {
            Assert.Equal(HttpStatusCode.Forbidden, (await ProgressAsync(client, id, 10)).StatusCode);
        }

        Assert.Equal(HttpStatusCode.Unauthorized, (await factory.CreateClient().GetAsync(List(s.ProjectId))).StatusCode);
    }

    [Fact]
    public async Task Unknown_records_are_404()
    {
        var s = await _projects.ProjectAsync();

        foreach (var response in new[]
                 {
                     await s.Pi.Client.GetAsync(List(int.MaxValue)),
                     await s.Pi.Client.PostAsJsonAsync(List(int.MaxValue), Request()),
                     await s.Pi.Client.PutAsJsonAsync(One(int.MaxValue), Request()),
                     await s.Pi.Client.DeleteAsync(One(int.MaxValue)),
                     await ProgressAsync(s.Pi.Client, int.MaxValue, 10),
                 })
        {
            await AssertProblemAsync(response, HttpStatusCode.NotFound, ErrorCodes.NotFound);
        }
    }
}
