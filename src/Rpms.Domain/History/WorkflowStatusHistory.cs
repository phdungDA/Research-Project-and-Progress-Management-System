using Rpms.Domain.Enums;

namespace Rpms.Domain.History;

/// <summary>One status change of a workflow entity (SRS 5.2), written in the same transaction as the change.</summary>
public class WorkflowStatusHistory
{
    public int HistoryId { get; set; }
    public WorkflowEntityType EntityType { get; set; }
    public int EntityId { get; set; }
    public string? FromStatus { get; set; }
    public string ToStatus { get; set; } = string.Empty;
    public int ChangedBy { get; set; }
    public DateTime ChangedAt { get; set; }
    public string? Note { get; set; }
}
