using Rpms.Domain.Enums;

namespace Rpms.Application.History;

/// <summary>
/// Writes Workflow_Status_History rows (SRS 2.2, AGENTS.md section 9). Call <see cref="Record{TStatus}"/> for EVERY
/// status change of a Call, Proposal, Review, Project, Deliverable or Expense, before the same SaveChangesAsync
/// that persists the change, so both succeed or fail together. It only adds the row to the DbContext; it never saves.
/// For a newly created entity the id is only known after the first save: open
/// <c>db.Database.BeginTransactionAsync</c>, save the entity, record, save again, then commit.
/// </summary>
public interface IStatusHistoryService
{
    /// <param name="from">Previous status, or null when the entity is created.</param>
    void Record<TStatus>(WorkflowEntityType entityType, int entityId, TStatus? from, TStatus to, string? note = null)
        where TStatus : struct, Enum;
}
