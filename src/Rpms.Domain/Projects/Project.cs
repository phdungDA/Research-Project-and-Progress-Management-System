using Rpms.Domain.Enums;
using Rpms.Domain.Organisations;
using Rpms.Domain.Proposals;

namespace Rpms.Domain.Projects;

/// <summary>Funded project, 1:1 with an APPROVED proposal (SRS 5.1 #09).</summary>
public class Project
{
    public int ProjectId { get; set; }
    public int ProposalId { get; set; }
    public int OrgId { get; set; }
    public string ProjectCode { get; set; } = string.Empty;
    public DateOnly StartDate { get; set; }
    public DateOnly EndDate { get; set; }
    public ProjectStatus Status { get; set; } = ProjectStatus.Active;
    public string? CancelReason { get; set; }

    public Proposal? Proposal { get; set; }
    public Organisation? Organisation { get; set; }
}
