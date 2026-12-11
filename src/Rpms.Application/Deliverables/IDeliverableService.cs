using Rpms.Contracts.Common;
using Rpms.Contracts.Deliverables;

namespace Rpms.Application.Deliverables;

/// <summary>The uploaded file as the controller received it.</summary>
public sealed record DeliverableFile(string FileName, long Length, Stream Content);

public interface IDeliverableService
{
    Task<PagedResult<DeliverableResponse>> ListAsync(int projectId, DeliverableListQuery query, CancellationToken ct);

    Task<DeliverableResponse> CreateAsync(
        int projectId, CreateDeliverableForm form, DeliverableFile? file, CancellationToken ct);

    /// <summary>REJECTED → SUBMITTED with a new file (SRS 2.2).</summary>
    Task<DeliverableResponse> ResubmitAsync(
        int deliverableId, DeliverableForm form, DeliverableFile? file, CancellationToken ct);

    Task<DeliverableFileResponse> GetFileLinkAsync(int deliverableId, CancellationToken ct);

    /// <summary>SUBMITTED → VERIFIED / REJECTED by a Research Office user outside the project.</summary>
    Task<DeliverableResponse> VerifyAsync(int deliverableId, VerifyDeliverableRequest request, CancellationToken ct);
}
