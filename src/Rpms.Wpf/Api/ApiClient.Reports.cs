using System.Net.Http;
using Rpms.Contracts.Calls;
using Rpms.Contracts.Common;
using Rpms.Contracts.Organisations;
using Rpms.Contracts.Reports;

namespace Rpms.Wpf.Api;

/// <summary>Calls of SCR-08 (SRS 7.2 Reports) and the lookups of its filters.</summary>
public sealed partial class ApiClient
{
    /// <summary>GET /reports/aggregate; <paramref name="query"/> is the query string without the "?".</summary>
    public Task<AggregateReportResponse> GetReportAsync(string query, CancellationToken ct = default) =>
        GetAsync<AggregateReportResponse>($"reports/aggregate?{query.TrimStart('?')}", ct);

    /// <summary>GET /reports/drilldown: the records behind one indicator, table cell or chart column.</summary>
    public Task<PagedResult<DrilldownRow>> GetDrilldownAsync(string query, CancellationToken ct = default) =>
        GetAsync<PagedResult<DrilldownRow>>($"reports/drilldown?{query.TrimStart('?')}", ct);

    /// <summary>GET /reports/export: the file bytes and the name the server suggests.</summary>
    public async Task<(byte[] Content, string FileName)> ExportReportAsync(
        string query, string format, CancellationToken ct = default)
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, $"reports/export?{query.TrimStart('?')}&format={format}");
        using var response = await SendAsync(request, ct);
        var name = response.Content.Headers.ContentDisposition is { } disposition
            ? (disposition.FileNameStar ?? disposition.FileName)?.Trim('"')
            : null;
        return (await response.Content.ReadAsByteArrayAsync(ct), name ?? $"rpms-report.{format}");
    }

    public Task<PagedResult<OrganisationResponse>> GetOrganisationsAsync(CancellationToken ct = default) =>
        GetAsync<PagedResult<OrganisationResponse>>("organisations?pageSize=100", ct);

    public Task<PagedResult<CallSummaryResponse>> GetCallsAsync(CancellationToken ct = default) =>
        GetAsync<PagedResult<CallSummaryResponse>>("calls?pageSize=100", ct);
}
