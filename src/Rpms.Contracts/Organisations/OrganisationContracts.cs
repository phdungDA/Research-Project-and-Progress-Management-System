using Rpms.Contracts.Common;

namespace Rpms.Contracts.Organisations;

/// <summary>Query of GET /api/v1/organisations; search matches code or name.</summary>
public class OrganisationListQuery : ListQuery
{
    /// <summary>FACULTY, INSTITUTE, LAB or EXTERNAL.</summary>
    public string? OrgType { get; set; }

    public bool? IsActive { get; set; }

    /// <summary>Only the direct children of this unit.</summary>
    public int? ParentOrgId { get; set; }
}

public sealed record OrganisationResponse(int OrgId, int? ParentOrgId, string Code, string Name, string OrgType, bool IsActive);

/// <summary>Body of POST and PUT /api/v1/organisations.</summary>
public sealed record OrganisationRequest(string Code, string Name, string OrgType, int? ParentOrgId = null, bool IsActive = true);
