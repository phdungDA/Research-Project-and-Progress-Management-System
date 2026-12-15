namespace Rpms.Domain;

/// <summary>The 6 system roles (SRS 2.3, AGENTS.md section 8). ROLE_PI includes every permission of ROLE_RES.</summary>
public static class Roles
{
    public const string Researcher = "ROLE_RES";
    public const string PrincipalInvestigator = "ROLE_PI";
    public const string Reviewer = "ROLE_REV";
    public const string ResearchOffice = "ROLE_RO";
    public const string Committee = "ROLE_COM";
    public const string Admin = "ROLE_ADM";

    public static readonly IReadOnlyList<string> All =
        [Researcher, PrincipalInvestigator, Reviewer, ResearchOffice, Committee, Admin];
}
