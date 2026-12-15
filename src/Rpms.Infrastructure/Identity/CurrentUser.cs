using System.Globalization;
using Microsoft.AspNetCore.Http;
using Rpms.Application.Common;

namespace Rpms.Infrastructure.Identity;

/// <summary>ICurrentUser backed by the JWT principal of the current request.</summary>
public sealed class CurrentUser(IHttpContextAccessor accessor) : ICurrentUser
{
    private System.Security.Claims.ClaimsPrincipal? Principal => accessor.HttpContext?.User;

    public bool IsAuthenticated => Principal?.Identity?.IsAuthenticated == true;

    public int UserId =>
        int.TryParse(Principal?.FindFirst(RpmsClaims.UserId)?.Value, NumberStyles.None, CultureInfo.InvariantCulture, out var id)
            ? id
            : throw new InvalidOperationException("There is no signed-in user.");

    public string? Email => Principal?.FindFirst(RpmsClaims.Email)?.Value;

    public IReadOnlyCollection<string> Roles =>
        Principal?.FindAll(RpmsClaims.Role).Select(c => c.Value).ToArray() ?? [];

    public bool IsInRole(string role) => Roles.Contains(role);
}
