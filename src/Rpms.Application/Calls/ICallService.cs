using Rpms.Contracts.Calls;
using Rpms.Contracts.Common;

namespace Rpms.Application.Calls;

/// <summary>Calls, criteria and committee (SRS 7.2, 2.2, BR-04, BR-06, SCR-02). Write operations belong to the Research Office.</summary>
public interface ICallService
{
    /// <summary>Lists the calls the caller may see (SRS 4.4): RO and Admin all; Researcher and PI PUBLISHED/CLOSED; Committee own calls.</summary>
    Task<PagedResult<CallSummaryResponse>> ListAsync(CallListQuery query, CancellationToken ct);

    /// <summary>404 when missing; 403 ERR_FORBIDDEN_RESOURCE when the call is outside the caller's scope.</summary>
    Task<CallDetailResponse> GetAsync(int callId, CancellationToken ct);

    /// <summary>Creates a DRAFT call. open_date &gt;= close_date → 422 ERR_INVALID_DATE_RANGE; duplicate code → 400.</summary>
    Task<CallDetailResponse> CreateAsync(CallRequest request, CancellationToken ct);

    /// <summary>DRAFT only, otherwise 409 ERR_INVALID_STATE_TRANSITION.</summary>
    Task<CallDetailResponse> UpdateAsync(int callId, CallRequest request, CancellationToken ct);

    /// <summary>DRAFT only (TC-31), otherwise 409 ERR_INVALID_STATE_TRANSITION. Criteria and committee go with it.</summary>
    Task DeleteAsync(int callId, CancellationToken ct);

    /// <summary>Replaces the criteria; DRAFT only (BR-06). The weight total is checked on publishing, not here.</summary>
    Task<CallDetailResponse> ReplaceCriteriaAsync(int callId, ReplaceCriteriaRequest request, CancellationToken ct);

    /// <summary>Replaces the committee; DRAFT or PUBLISHED. Every account must hold ROLE_COM.</summary>
    Task<CallDetailResponse> ReplaceCommitteeAsync(int callId, ReplaceCommitteeRequest request, CancellationToken ct);

    /// <summary>DRAFT → PUBLISHED; criteria weights must sum to exactly 100 (BR-06, TC-03).</summary>
    Task<CallDetailResponse> PublishAsync(int callId, CancellationToken ct);

    /// <summary>PUBLISHED → CLOSED (manual).</summary>
    Task<CallDetailResponse> CloseAsync(int callId, CancellationToken ct);
}
