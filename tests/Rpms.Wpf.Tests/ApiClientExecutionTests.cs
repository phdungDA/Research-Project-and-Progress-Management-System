using System.Net;
using System.Net.Http;
using Rpms.Contracts.Budgets;
using Rpms.Contracts.Common;
using Rpms.Contracts.Deliverables;
using Rpms.Contracts.Expenses;
using Rpms.Contracts.Milestones;
using Rpms.Wpf.Api;

namespace Rpms.Wpf.Tests;

public sealed class ApiClientExecutionTests
{
    private static readonly MilestoneResponse Milestone =
        new(5, 1, "M1", "Design", new DateOnly(2026, 6, 1), 0, "PLANNED", null, false);

    private static PagedResult<T> Page<T>(params T[] items) => PagedResult<T>.Create(items, 1, 20, items.Length);

    [Fact]
    public async Task Milestone_calls_use_the_endpoints_of_the_catalogue()
    {
        var api = new FakeApi((r, _) => r.Method == HttpMethod.Delete
            ? new HttpResponseMessage(HttpStatusCode.NoContent)
            : r.Method == HttpMethod.Get ? FakeApi.Ok(Page(Milestone)) : FakeApi.Ok(Milestone));

        var request = new MilestoneRequest("M1", "Design", new DateOnly(2026, 6, 1));
        await api.Client.GetMilestonesAsync(1);
        await api.Client.CreateMilestoneAsync(1, request);
        await api.Client.UpdateMilestoneAsync(5, request);
        await api.Client.UpdateMilestoneProgressAsync(5, new MilestoneProgressRequest(40));
        await api.Client.DeleteMilestoneAsync(5);

        Assert.Equal(
            ["GET projects/1/milestones?pageSize=100&sortBy=dueDate", "POST projects/1/milestones", "PUT milestones/5",
             "PATCH milestones/5/progress", "DELETE milestones/5"],
            api.Calls);
        Assert.Contains("\"completionPct\":40", api.Requests[3].Body);
        Assert.Contains("\"dueDate\":\"2026-06-01\"", api.Requests[1].Body);
    }

    [Fact]
    public async Task Upload_sends_a_multipart_form_with_the_file_part()
    {
        var path = Path.Combine(Path.GetTempPath(), $"{Guid.NewGuid():N}.pdf");
        await File.WriteAllTextAsync(path, "%PDF-1.4");
        try
        {
            var created = new DeliverableResponse(9, 1, 5, "M1", "Report", "REPORT", true, "r.pdf", "SUBMITTED", null, 1, "U", DateTime.UtcNow, null, null);
            var api = new FakeApi((_, _) => FakeApi.Ok(created, HttpStatusCode.Created));

            var result = await api.Client.UploadDeliverableAsync(
                1, new CreateDeliverableForm { Title = "Report", Type = "REPORT", MilestoneId = 5, IsRequired = true }, path);

            Assert.Equal(9, result.DeliverableId);
            Assert.Equal("POST projects/1/deliverables", api.Requests[0].Call);
            var body = api.Requests[0].Body!;
            Assert.Contains("name=Title", body);
            Assert.Contains("name=MilestoneId", body);
            Assert.Contains("name=IsRequired", body);
            Assert.Contains("name=file; filename=", body);
            Assert.Contains("%PDF-1.4", body);
        }
        finally
        {
            File.Delete(path);
        }
    }

    [Fact]
    public async Task Resubmit_verify_file_budget_and_expense_calls_use_the_endpoints_of_the_catalogue()
    {
        var path = Path.Combine(Path.GetTempPath(), $"{Guid.NewGuid():N}.csv");
        await File.WriteAllTextAsync(path, "a,b");
        try
        {
            var deliverable = new DeliverableResponse(9, 1, null, null, "R", "REPORT", false, "r.csv", "SUBMITTED", null, 1, "U", DateTime.UtcNow, null, null);
            var budget = new ProjectBudgetResponse(1, 100m, 0m, 0m, []);
            var expense = new ExpenseResponse(3, 1, 2, "TRAVEL", "Bus", 10m, new DateOnly(2026, 1, 2), null, "PENDING_PI", 1, "U", null, null, null, null);
            var api = new FakeApi((r, _) => r.RequestUri!.AbsolutePath.EndsWith("/file")
                ? FakeApi.Ok(new DeliverableFileResponse("https://x/y?sig=1", "r.csv", DateTime.UtcNow.AddMinutes(10)))
                : r.RequestUri.AbsolutePath.Contains("budgets") ? FakeApi.Ok(budget)
                : r.RequestUri.AbsolutePath.Contains("expenses") && r.Method == HttpMethod.Get ? FakeApi.Ok(Page(expense))
                : r.RequestUri.AbsolutePath.Contains("expenses") ? FakeApi.Ok(expense)
                : FakeApi.Ok(deliverable));

            await api.Client.ResubmitDeliverableAsync(9, new DeliverableForm { Title = "R", Type = "REPORT" }, path);
            var link = await api.Client.GetDeliverableFileAsync(9);
            await api.Client.VerifyDeliverableAsync(9, new VerifyDeliverableRequest("REJECTED", "Blurry"));
            await api.Client.GetBudgetsAsync(1);
            await api.Client.UpdateBudgetsAsync(1, new UpdateBudgetsRequest([new BudgetLineRequest("TRAVEL", 10m)]));
            await api.Client.GetExpensesAsync(1, "page=2&status=APPROVED");
            await api.Client.CreateExpenseAsync(1, new CreateExpenseRequest(2, "Bus", 10m, new DateOnly(2026, 1, 2), null));
            await api.Client.ConfirmExpenseAsync(3);
            await api.Client.ApproveExpenseAsync(3);
            await api.Client.RejectExpenseAsync(3, new RejectExpenseRequest("No invoice"));

            Assert.Equal("https://x/y?sig=1", link.Url);
            Assert.Equal(
                ["PUT deliverables/9", "GET deliverables/9/file", "PATCH deliverables/9/verify", "GET projects/1/budgets",
                 "PUT projects/1/budgets", "GET projects/1/expenses?page=2&status=APPROVED", "POST projects/1/expenses",
                 "PATCH expenses/3/confirm", "PATCH expenses/3/approve", "PATCH expenses/3/reject"],
                api.Calls);
            Assert.Contains("\"status\":\"REJECTED\"", api.Requests[2].Body);
        }
        finally
        {
            File.Delete(path);
        }
    }

    [Fact]
    public async Task A_problem_response_becomes_an_ApiException_with_field_errors()
    {
        var api = new FakeApi((_, _) => FakeApi.Problem(
            HttpStatusCode.BadRequest, "ERR_VALIDATION", "Invalid", new Dictionary<string, string[]> { ["code"] = ["Code is taken."] }));

        var error = await Assert.ThrowsAsync<ApiException>(() =>
            api.Client.CreateMilestoneAsync(1, new MilestoneRequest("M1", "x", new DateOnly(2026, 1, 1))));

        Assert.Equal("ERR_VALIDATION", error.ErrorCode);
        Assert.Equal(["Code is taken."], error.FieldErrors["code"]);
    }
}
