using Rpms.Contracts.Common;

namespace Rpms.Contracts.Deliverables;

/// <summary>Query of GET /api/v1/projects/{id}/deliverables; search matches the title or file name.</summary>
public class DeliverableListQuery : ListQuery
{
    /// <summary>SUBMITTED, VERIFIED or REJECTED.</summary>
    public string? Status { get; set; }

    /// <summary>REPORT, PAPER, SOFTWARE or DATASET.</summary>
    public string? Type { get; set; }

    public int? MilestoneId { get; set; }
}

/// <summary>Form fields of PUT /api/v1/deliverables/{id}, sent with the part <c>file</c> (multipart/form-data).</summary>
public class DeliverableForm
{
    public string? Title { get; set; }

    /// <summary>REPORT, PAPER, SOFTWARE or DATASET.</summary>
    public string? Type { get; set; }

    public int? MilestoneId { get; set; }
}

/// <summary>Form fields of POST /api/v1/projects/{id}/deliverables.</summary>
public sealed class CreateDeliverableForm : DeliverableForm
{
    /// <summary>A required deliverable must be VERIFIED before the final evaluation (BR-09).</summary>
    public bool? IsRequired { get; set; }
}

/// <summary>Body of PATCH /api/v1/deliverables/{id}/verify.</summary>
/// <param name="Status">VERIFIED or REJECTED.</param>
/// <param name="Reason">Required when rejecting.</param>
public sealed record VerifyDeliverableRequest(string Status, string? Reason);

public sealed record DeliverableResponse(
    int DeliverableId,
    int ProjectId,
    int? MilestoneId,
    string? MilestoneCode,
    string Title,
    string Type,
    bool IsRequired,
    string OriginalFileName,
    string Status,
    string? RejectReason,
    int SubmittedBy,
    string? SubmittedByName,
    DateTime SubmittedAt,
    int? VerifiedBy,
    DateTime? VerifiedAt);

/// <summary>Response of GET /api/v1/deliverables/{id}/file: a read-only link valid for 10 minutes.</summary>
public sealed record DeliverableFileResponse(string Url, string FileName, DateTime ExpiresAt);
