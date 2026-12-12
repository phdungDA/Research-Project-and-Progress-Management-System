using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Rpms.Application.Deliverables;
using Rpms.Infrastructure.Storage;

namespace Rpms.Api.Controllers;

/// <summary>
/// Plays the part of Azure for <see cref="LocalFileStorage"/> links on a developer machine: like a SAS link it needs
/// no sign-in, only a valid signature before it expires. Not part of the API contract; 404 when Azure is configured.
/// </summary>
[ApiController]
[ApiExplorerSettings(IgnoreApi = true)]
public sealed class LocalFilesController(IFileStorage storage) : ControllerBase
{
    [HttpGet(LocalFileStorage.LinkPath + "{**blobName}")]
    [AllowAnonymous]
    public IActionResult Download(string blobName, long expires, string name, string signature)
    {
        var content = (storage as LocalFileStorage)?.OpenRead(blobName, name, expires, signature);
        return content is null ? NotFound() : File(content, "application/octet-stream", name);
    }
}
