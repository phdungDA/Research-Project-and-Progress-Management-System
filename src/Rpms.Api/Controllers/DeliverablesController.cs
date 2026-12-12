using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Rpms.Api.Authorization;
using Rpms.Application.Deliverables;
using Rpms.Contracts.Common;
using Rpms.Contracts.Deliverables;

namespace Rpms.Api.Controllers;

/// <summary>SRS 7.2 Deliverables: members upload, the Research Office verifies (SCR-06).</summary>
[ApiController]
[Route("api/v1")]
[Produces("application/json")]
[ProducesResponseType<ProblemDetails>(StatusCodes.Status401Unauthorized)]
[ProducesResponseType<ProblemDetails>(StatusCodes.Status403Forbidden)]
[ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
public sealed class DeliverablesController(IDeliverableService deliverables) : ControllerBase
{
    /// <summary>Room for the file limit plus the multipart framing and text fields.</summary>
    private const long MaxRequestBytes = DeliverableService.MaxFileBytes + 64 * 1024;

    /// <summary>Lists the deliverables of a project in the caller's scope.</summary>
    [HttpGet("projects/{id:int}/deliverables")]
    [Authorize(Policy = Policies.ViewProjects)]
    [ProducesResponseType<PagedResult<DeliverableResponse>>(StatusCodes.Status200OK)]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest)]
    public async Task<IActionResult> ListAsync(
        int id, [FromQuery] DeliverableListQuery query, CancellationToken ct) =>
        Ok(await deliverables.ListAsync(id, query, ct));

    /// <summary>Uploads a .pdf, .docx, .zip or .csv of at most 20 MB to an ACTIVE project (BR-10).</summary>
    [HttpPost("projects/{id:int}/deliverables")]
    [Authorize(Policy = Policies.UpdateProgress)]
    [Consumes("multipart/form-data")]
    [RequestSizeLimit(MaxRequestBytes)]
    [ProducesResponseType<DeliverableResponse>(StatusCodes.Status201Created)]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    public async Task<IActionResult> CreateAsync(
        int id, [FromForm] CreateDeliverableForm form, IFormFile? file, CancellationToken ct)
    {
        await using var content = file?.OpenReadStream();
        var created = await deliverables.CreateAsync(id, form, ToFile(file, content), ct);
        return Created($"/api/v1/deliverables/{created.DeliverableId}", created);
    }

    /// <summary>Resubmits a REJECTED deliverable with a new file: REJECTED → SUBMITTED.</summary>
    [HttpPut("deliverables/{id:int}")]
    [Authorize(Policy = Policies.UpdateProgress)]
    [Consumes("multipart/form-data")]
    [RequestSizeLimit(MaxRequestBytes)]
    [ProducesResponseType<DeliverableResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    public async Task<IActionResult> ResubmitAsync(
        int id, [FromForm] DeliverableForm form, IFormFile? file, CancellationToken ct)
    {
        await using var content = file?.OpenReadStream();
        return Ok(await deliverables.ResubmitAsync(id, form, ToFile(file, content), ct));
    }

    /// <summary>A read-only link to the file, valid for 10 minutes.</summary>
    [HttpGet("deliverables/{id:int}/file")]
    [Authorize(Policy = Policies.DownloadDeliverables)]
    [ProducesResponseType<DeliverableFileResponse>(StatusCodes.Status200OK)]
    public async Task<IActionResult> GetFileAsync(int id, CancellationToken ct)
    {
        var link = await deliverables.GetFileLinkAsync(id, ct);

        // The local store answers with a path of this API; Azure answers with the full SAS address.
        return Ok(link.Url.StartsWith('/')
            ? link with { Url = $"{Request.Scheme}://{Request.Host}{Request.PathBase}{link.Url}" }
            : link);
    }

    /// <summary>The Research Office verifies a SUBMITTED deliverable or rejects it with a reason.</summary>
    [HttpPatch("deliverables/{id:int}/verify")]
    [Authorize(Policy = Policies.VerifyDeliverables)]
    [ProducesResponseType<DeliverableResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    public async Task<IActionResult> VerifyAsync(int id, VerifyDeliverableRequest request, CancellationToken ct) =>
        Ok(await deliverables.VerifyAsync(id, request, ct));

    private static DeliverableFile? ToFile(IFormFile? file, Stream? content) =>
        file is null ? null : new DeliverableFile(file.FileName, file.Length, content!);
}
