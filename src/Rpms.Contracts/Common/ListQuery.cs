namespace Rpms.Contracts.Common;

/// <summary>
/// Query-string parameters shared by every list endpoint (SRS 7.1). Module queries derive from it and add their filters
/// (status, callId, orgId…). Bind with [FromQuery]; paging, filtering and sorting then run in SQL.
/// </summary>
public class ListQuery
{
    public const int DefaultPageSize = 20;
    public const int MaxPageSize = 100;

    public int Page { get; set; } = 1;

    public int PageSize { get; set; } = DefaultPageSize;

    public string? Search { get; set; }

    public string? SortBy { get; set; }

    /// <summary>"asc" (default) or "desc".</summary>
    public string SortDir { get; set; } = "asc";

    public bool Descending => string.Equals(SortDir, "desc", StringComparison.OrdinalIgnoreCase);
}
