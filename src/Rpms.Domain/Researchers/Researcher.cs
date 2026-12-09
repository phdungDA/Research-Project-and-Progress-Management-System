using Rpms.Domain.Organisations;

namespace Rpms.Domain.Researchers;

/// <summary>Researcher profile (SRS 5.1 #03), optionally linked to a login account.</summary>
public class Researcher
{
    public int ResearcherId { get; set; }
    public int? UserId { get; set; }
    public int OrgId { get; set; }
    public string FullName { get; set; } = string.Empty;
    public string Email { get; set; } = string.Empty;
    public string? AcademicTitle { get; set; }
    public string? Orcid { get; set; }

    public Organisation? Organisation { get; set; }
    public Reviewer? Reviewer { get; set; }
}
