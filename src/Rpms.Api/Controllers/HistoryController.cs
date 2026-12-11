using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Rpms.Application.History;
using Rpms.Contracts.Common;
using Rpms.Contracts.History;

namespace Rpms.Api.Controllers;

/// <summary>SRS 7.2 Status History: the status changes of one record (history tab of the detail screens).</summary>
[ApiController]
[Route("api/v1/history")]
[Produces("application/json")]
[ProducesResponseType<ProblemDetails>(StatusCodes.Status401Unauthorized)]
public sealed class HistoryController(IHistoryService history) : ControllerBase
{
    /// <summary>
    /// History of one record. Access follows the source record, so there is no role policy: the caller needs the right
    /// to read that record (403 ERR_FORBIDDEN_RESOURCE), and an unknown record is 404.
    /// </summary>
    [HttpGet]
    [Authorize]
    [ProducesResponseType<PagedResult<HistoryEntryResponse>>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status403Forbidden)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> ListAsync([FromQuery] HistoryQuery query, CancellationToken ct) =>
        Ok(await history.ListAsync(query, ct));
}
