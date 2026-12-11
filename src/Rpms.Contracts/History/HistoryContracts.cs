using Rpms.Contracts.Common;

namespace Rpms.Contracts.History;

/// <summary>
/// Query of GET /api/v1/history (SRS 7.2): <c>entityType</c> is CALL, PROPOSAL, REVIEW, PROJECT, DELIVERABLE or EXPENSE.
/// Rows come oldest first; <c>sortDir=desc</c> puts the newest first. There is no search.
/// </summary>
public class HistoryQuery : ListQuery
{
    public string? EntityType { get; set; }

    public int? EntityId { get; set; }
}

/// <summary>
/// One status change. <c>fromStatus</c> is null for the creation row. <c>changedBy</c> and <c>changedByName</c> are null
/// for a caller who may not know the reviewer (blind review).
/// </summary>
public sealed record HistoryEntryResponse(
    int HistoryId,
    string? FromStatus,
    string ToStatus,
    int? ChangedBy,
    string? ChangedByName,
    DateTime ChangedAt,
    string? Note);
