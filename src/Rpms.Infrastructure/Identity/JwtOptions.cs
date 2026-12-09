namespace Rpms.Infrastructure.Identity;

/// <summary>
/// "Jwt" configuration section. SigningKey is a secret: set it with User Secrets or Azure App Settings,
/// never in appsettings.json (AGENTS.md section 14).
/// </summary>
public sealed class JwtOptions
{
    public const string SectionName = "Jwt";

    public string Issuer { get; set; } = "rpms-api";
    public string Audience { get; set; } = "rpms-clients";
    public string SigningKey { get; set; } = string.Empty;

    /// <summary>Token lifetime; SRS 4.3 fixes it at 60 minutes.</summary>
    public int ExpiresMinutes { get; set; } = 60;
}

/// <summary>Claim names used in RPMS tokens (inbound claim mapping is turned off).</summary>
public static class RpmsClaims
{
    public const string UserId = "sub";
    public const string Email = "email";
    public const string Role = "role";
}
