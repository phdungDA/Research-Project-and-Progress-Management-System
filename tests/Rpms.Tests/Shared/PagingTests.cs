using Rpms.Application.Common;
using Rpms.Contracts.Common;

namespace Rpms.Tests.Shared;

public class PagingTests
{
    [Theory]
    [InlineData(0, 20, 0)]
    [InlineData(57, 20, 3)]
    [InlineData(60, 20, 3)]
    [InlineData(61, 20, 4)]
    public void Total_pages_is_the_rounded_up_count(int totalCount, int pageSize, int expectedPages)
    {
        var result = PagedResult<int>.Create([], 1, pageSize, totalCount);

        Assert.Equal(expectedPages, result.TotalPages);
    }

    [Fact]
    public void Defaults_follow_the_srs()
    {
        var query = new ListQuery();

        Assert.Equal(1, query.Page);
        Assert.Equal(20, query.PageSize);
        Assert.False(query.Descending);
    }

    [Theory]
    [InlineData(1, 20, "asc", true)]
    [InlineData(2, 100, "DESC", true)]
    [InlineData(0, 20, "asc", false)]
    [InlineData(1, 0, "asc", false)]
    [InlineData(1, 101, "asc", false)]
    [InlineData(1, 20, "sideways", false)]
    public void List_query_validator_enforces_paging_limits(int page, int pageSize, string sortDir, bool valid)
    {
        var result = new ListQueryValidator().Validate(new ListQuery { Page = page, PageSize = pageSize, SortDir = sortDir });

        Assert.Equal(valid, result.IsValid);
    }
}
