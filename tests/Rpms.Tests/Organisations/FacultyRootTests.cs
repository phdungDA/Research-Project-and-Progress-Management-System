using Rpms.Domain.Enums;
using Rpms.Domain.Organisations;

namespace Rpms.Tests.Organisations;

public class FacultyRootTests
{
    private static readonly Dictionary<int, Organisation> Units = new[]
    {
        Unit(1, null, OrgType.Faculty),
        Unit(2, 1, OrgType.Lab),        // department of faculty 1
        Unit(3, 2, OrgType.Lab),        // group inside that department
        Unit(4, 1, OrgType.Institute),  // institute inside faculty 1
        Unit(5, null, OrgType.External),
        Unit(6, 5, OrgType.External),
        Unit(7, null, OrgType.Lab),     // no faculty or institute above it
        Unit(8, 7, OrgType.Lab),
        Unit(9, 7, OrgType.Institute),
    }.ToDictionary(o => o.OrgId);

    private static Organisation Unit(int id, int? parentId, OrgType type) =>
        new() { OrgId = id, ParentOrgId = parentId, OrgType = type };

    [Theory]
    [InlineData(1, 1)] // a faculty is its own root
    [InlineData(3, 1)] // any depth below the faculty
    [InlineData(4, 1)] // the ancestor closest to the root wins
    [InlineData(9, 9)]
    [InlineData(5, 5)] // EXTERNAL units compare org_id directly
    [InlineData(6, 6)]
    [InlineData(7, 7)] // no FACULTY / INSTITUTE ancestor: itself
    [InlineData(8, 8)]
    public void Faculty_root_follows_the_unit_tree(int orgId, int expected) =>
        Assert.Equal(expected, FacultyRoot.Of(orgId, Units));

    [Fact]
    public void A_cycle_in_the_data_does_not_hang()
    {
        var units = new[] { Unit(1, 2, OrgType.Lab), Unit(2, 1, OrgType.Faculty) }.ToDictionary(o => o.OrgId);

        Assert.Equal(2, FacultyRoot.Of(1, units));
    }
}
