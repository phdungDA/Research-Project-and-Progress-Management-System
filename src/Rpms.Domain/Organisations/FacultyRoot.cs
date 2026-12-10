using Rpms.Domain.Enums;

namespace Rpms.Domain.Organisations;

/// <summary>The faculty-level unit of a unit, compared by BR-01 (SRS 5.1 #04).</summary>
public static class FacultyRoot
{
    /// <summary>
    /// Returns the id of the ancestor of <paramref name="orgId"/> (itself included) that is closest to the root
    /// of the tree and has type FACULTY or INSTITUTE. EXTERNAL units, and units with no such ancestor, are their
    /// own faculty root, so BR-01 compares their org_id directly.
    /// </summary>
    /// <param name="units">Every unit of the tree, keyed by id.</param>
    public static int Of(int orgId, IReadOnlyDictionary<int, Organisation> units)
    {
        var unit = units[orgId];
        if (unit.OrgType == OrgType.External)
        {
            return orgId;
        }

        var root = orgId;
        var visited = new HashSet<int>();
        // "visited" stops the walk if bad data ever makes a unit its own ancestor.
        while (visited.Add(unit.OrgId))
        {
            if (unit.OrgType is OrgType.Faculty or OrgType.Institute)
            {
                root = unit.OrgId;
            }

            if (unit.ParentOrgId is not { } parentId)
            {
                break;
            }

            unit = units[parentId];
        }

        return root;
    }
}
