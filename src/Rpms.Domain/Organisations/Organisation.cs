using Rpms.Domain.Enums;

namespace Rpms.Domain.Organisations;

/// <summary>Unit tree node (SRS 5.1 #04). The faculty root is used by BR-01.</summary>
public class Organisation
{
    public int OrgId { get; set; }
    public int? ParentOrgId { get; set; }
    public string Code { get; set; } = string.Empty;
    public string Name { get; set; } = string.Empty;
    public OrgType OrgType { get; set; }
    public bool IsActive { get; set; } = true;

    public Organisation? Parent { get; set; }
    public List<Organisation> Children { get; set; } = [];
}
