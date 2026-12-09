using Microsoft.EntityFrameworkCore;
using Rpms.Contracts.Common;

namespace Rpms.Application.Common;

public static class PagedQueryExtensions
{
    /// <summary>
    /// Counts, then reads one page, both in SQL. Filter and ORDER the query first (a stable order, for example by id,
    /// is required for paging to be deterministic), then project to the DTO with Select.
    /// </summary>
    public static async Task<PagedResult<T>> ToPagedResultAsync<T>(this IQueryable<T> source, ListQuery query, CancellationToken ct)
    {
        var totalCount = await source.CountAsync(ct);
        var items = await source
            .Skip((query.Page - 1) * query.PageSize)
            .Take(query.PageSize)
            .ToListAsync(ct);

        return PagedResult<T>.Create(items, query.Page, query.PageSize, totalCount);
    }
}
