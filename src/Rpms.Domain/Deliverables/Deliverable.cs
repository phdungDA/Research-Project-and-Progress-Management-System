using Rpms.Domain.Enums;
using Rpms.Domain.Milestones;
using Rpms.Domain.Projects;

namespace Rpms.Domain.Deliverables;

/// <summary>Project output; the file lives in a private Blob container (SRS 5.1 #11).</summary>
public class Deliverable
{
    public int DeliverableId { get; set; }
    public int ProjectId { get; set; }
    public int? MilestoneId { get; set; }
    public string Title { get; set; } = string.Empty;
    public DeliverableType Type { get; set; }
    public bool IsRequired { get; set; }
    public string BlobName { get; set; } = string.Empty;
    public string OriginalFileName { get; set; } = string.Empty;
    public DeliverableStatus Status { get; set; } = DeliverableStatus.Submitted;
    public string? RejectReason { get; set; }
    public int SubmittedBy { get; set; }
    public DateTime SubmittedAt { get; set; }
    public int? VerifiedBy { get; set; }
    public DateTime? VerifiedAt { get; set; }

    public Project? Project { get; set; }
    public Milestone? Milestone { get; set; }
}
