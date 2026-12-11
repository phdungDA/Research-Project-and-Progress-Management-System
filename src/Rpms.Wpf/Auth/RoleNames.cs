namespace Rpms.Wpf.Auth;

/// <summary>Role names as returned by GET /auth/me (SRS 2.3). WPF does not reference Rpms.Domain.</summary>
public static class RoleNames
{
    public const string Researcher = "ROLE_RES";
    public const string PrincipalInvestigator = "ROLE_PI";
    public const string Reviewer = "ROLE_REV";
    public const string ResearchOffice = "ROLE_RO";
    public const string Committee = "ROLE_COM";
    public const string Admin = "ROLE_ADM";
}
