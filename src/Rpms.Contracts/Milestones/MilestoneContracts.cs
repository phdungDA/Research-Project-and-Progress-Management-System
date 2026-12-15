using Rpms.Contracts.Common;

namespace Rpms.Contracts.Milestones;

/// <summary>Query of GET /api/v1/projects/{id}/milestones; search matches the code or title.</summary>
public class MilestoneListQuery : ListQuery
{
    /// <summary>PLANNED, IN_PROGRESS or COMPLETED.</summary>
    public string? Status { get; set; }
}

/// <summary>Body of POST /api/v1/projects/{id}/milestones and PUT /api/v1/milestones/{id}.</summary>
public sealed record MilestoneRequest(string Code, string Title, DateOnly DueDate);

/// <summary>Body of PATCH /api/v1/milestones/{id}/progress.</summary>
public sealed record MilestoneProgressRequest(int? CompletionPct);

/// <summary><c>IsOverdue</c> is computed: due date before today (Vietnam time) and not COMPLETED (SRS 2.2).</summary>
public sealed record MilestoneResponse(
    int MilestoneId,
    int ProjectId,
    string Code,
    string Title,
    DateOnly DueDate,
    int CompletionPct,
    string Status,
    DateTime? CompletedAt,
    bool IsOverdue);
