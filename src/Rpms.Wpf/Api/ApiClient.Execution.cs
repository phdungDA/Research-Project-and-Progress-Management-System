using System.IO;
using System.Globalization;
using System.Net.Http;
using System.Net.Http.Headers;
using Rpms.Contracts.Budgets;
using Rpms.Contracts.Common;
using Rpms.Contracts.Deliverables;
using Rpms.Contracts.Expenses;
using Rpms.Contracts.Milestones;
using Rpms.Contracts.Projects;

namespace Rpms.Wpf.Api;

/// <summary>
/// Calls of project execution (SCR-06, SCR-07): projects, milestones, deliverables, budgets and expenses
/// (SRS 7.2). Every failure is an <see cref="ApiException"/>.
/// </summary>
public sealed partial class ApiClient
{
    // ---- Projects ----

    public Task<PagedResult<ProjectSummaryResponse>> GetProjectsAsync(string query, CancellationToken ct = default) =>
        GetAsync<PagedResult<ProjectSummaryResponse>>($"projects?{query.TrimStart('?')}", ct);

    public Task<ProjectDetailResponse> GetProjectAsync(int projectId, CancellationToken ct = default) =>
        GetAsync<ProjectDetailResponse>($"projects/{projectId}", ct);

    // ---- Milestones ----

    public Task<PagedResult<MilestoneResponse>> GetMilestonesAsync(
        int projectId, string query = "pageSize=100&sortBy=dueDate", CancellationToken ct = default) =>
        GetAsync<PagedResult<MilestoneResponse>>($"projects/{projectId}/milestones?{query.TrimStart('?')}", ct);

    public Task<MilestoneResponse> CreateMilestoneAsync(
        int projectId, MilestoneRequest request, CancellationToken ct = default) =>
        PostAsync<MilestoneResponse>($"projects/{projectId}/milestones", request, ct);

    public Task<MilestoneResponse> UpdateMilestoneAsync(
        int milestoneId, MilestoneRequest request, CancellationToken ct = default) =>
        PutAsync<MilestoneResponse>($"milestones/{milestoneId}", request, ct);

    public Task DeleteMilestoneAsync(int milestoneId, CancellationToken ct = default) =>
        SendAsync(HttpMethod.Delete, $"milestones/{milestoneId}", null, ct);

    public Task<MilestoneResponse> UpdateMilestoneProgressAsync(
        int milestoneId, MilestoneProgressRequest request, CancellationToken ct = default) =>
        PatchAsync<MilestoneResponse>($"milestones/{milestoneId}/progress", request, ct);

    // ---- Deliverables ----

    public Task<PagedResult<DeliverableResponse>> GetDeliverablesAsync(
        int projectId, string query = "pageSize=100&sortBy=submittedAt&sortDir=desc", CancellationToken ct = default) =>
        GetAsync<PagedResult<DeliverableResponse>>($"projects/{projectId}/deliverables?{query.TrimStart('?')}", ct);

    /// <summary>POST /projects/{id}/deliverables as multipart/form-data with the part <c>file</c>.</summary>
    public async Task<DeliverableResponse> UploadDeliverableAsync(
        int projectId, CreateDeliverableForm form, string filePath, CancellationToken ct = default)
    {
        await using var file = File.OpenRead(filePath);
        using var content = DeliverableContent(form, file, Path.GetFileName(filePath));
        if (form.IsRequired is { } required)
        {
            content.Add(new StringContent(required ? "true" : "false"), nameof(CreateDeliverableForm.IsRequired));
        }

        using var request = new HttpRequestMessage(HttpMethod.Post, $"projects/{projectId}/deliverables") { Content = content };
        using var response = await SendAsync(request, ct);
        return await ReadAsync<DeliverableResponse>(response, ct);
    }

    /// <summary>PUT /deliverables/{id}: resubmits a REJECTED deliverable with a new file.</summary>
    public async Task<DeliverableResponse> ResubmitDeliverableAsync(
        int deliverableId, DeliverableForm form, string filePath, CancellationToken ct = default)
    {
        await using var file = File.OpenRead(filePath);
        using var content = DeliverableContent(form, file, Path.GetFileName(filePath));
        using var request = new HttpRequestMessage(HttpMethod.Put, $"deliverables/{deliverableId}") { Content = content };
        using var response = await SendAsync(request, ct);
        return await ReadAsync<DeliverableResponse>(response, ct);
    }

    public Task<DeliverableFileResponse> GetDeliverableFileAsync(int deliverableId, CancellationToken ct = default) =>
        GetAsync<DeliverableFileResponse>($"deliverables/{deliverableId}/file", ct);

    public Task<DeliverableResponse> VerifyDeliverableAsync(
        int deliverableId, VerifyDeliverableRequest request, CancellationToken ct = default) =>
        PatchAsync<DeliverableResponse>($"deliverables/{deliverableId}/verify", request, ct);

    private static MultipartFormDataContent DeliverableContent(DeliverableForm form, Stream file, string fileName)
    {
        var content = new MultipartFormDataContent
        {
            { new StringContent(form.Title ?? string.Empty), nameof(DeliverableForm.Title) },
            { new StringContent(form.Type ?? string.Empty), nameof(DeliverableForm.Type) },
        };
        if (form.MilestoneId is { } milestoneId)
        {
            content.Add(new StringContent(milestoneId.ToString(CultureInfo.InvariantCulture)), nameof(DeliverableForm.MilestoneId));
        }

        var part = new StreamContent(file);
        part.Headers.ContentType = new MediaTypeHeaderValue("application/octet-stream");
        content.Add(part, "file", fileName);
        return content;
    }

    // ---- Budgets ----

    public Task<ProjectBudgetResponse> GetBudgetsAsync(int projectId, CancellationToken ct = default) =>
        GetAsync<ProjectBudgetResponse>($"projects/{projectId}/budgets", ct);

    public Task<ProjectBudgetResponse> UpdateBudgetsAsync(
        int projectId, UpdateBudgetsRequest request, CancellationToken ct = default) =>
        PutAsync<ProjectBudgetResponse>($"projects/{projectId}/budgets", request, ct);

    // ---- Expenses ----

    public Task<PagedResult<ExpenseResponse>> GetExpensesAsync(
        int projectId, string query = "pageSize=20", CancellationToken ct = default) =>
        GetAsync<PagedResult<ExpenseResponse>>($"projects/{projectId}/expenses?{query.TrimStart('?')}", ct);

    public Task<ExpenseResponse> CreateExpenseAsync(
        int projectId, CreateExpenseRequest request, CancellationToken ct = default) =>
        PostAsync<ExpenseResponse>($"projects/{projectId}/expenses", request, ct);

    public Task<ExpenseResponse> ConfirmExpenseAsync(int expenseId, CancellationToken ct = default) =>
        PatchAsync<ExpenseResponse>($"expenses/{expenseId}/confirm", null, ct);

    public Task<ExpenseResponse> ApproveExpenseAsync(int expenseId, CancellationToken ct = default) =>
        PatchAsync<ExpenseResponse>($"expenses/{expenseId}/approve", null, ct);

    public Task<ExpenseResponse> RejectExpenseAsync(
        int expenseId, RejectExpenseRequest request, CancellationToken ct = default) =>
        PatchAsync<ExpenseResponse>($"expenses/{expenseId}/reject", request, ct);
}
