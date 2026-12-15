using Rpms.Domain.Enums;
using Rpms.Domain.Projects;

namespace Rpms.Domain.Milestones;

/// <summary>Project milestone (SRS 5.1 #10). "Overdue" is computed, never stored.</summary>
public class Milestone
{
    public int MilestoneId { get; set; }
    public int ProjectId { get; set; }
    public string Code { get; set; } = string.Empty;
    public string Title { get; set; } = string.Empty;
    public DateOnly DueDate { get; set; }
    public int CompletionPct { get; set; }
    public MilestoneStatus Status { get; set; } = MilestoneStatus.Planned;
    public DateTime? CompletedAt { get; set; }

    public Project? Project { get; set; }
}
