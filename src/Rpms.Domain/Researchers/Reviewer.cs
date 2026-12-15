namespace Rpms.Domain.Researchers;

/// <summary>Registered reviewer (SRS 5.1 #05). The unit comes from Researcher.OrgId.</summary>
public class Reviewer
{
    public int ReviewerId { get; set; }
    public int ResearcherId { get; set; }
    public string? ExpertiseAreas { get; set; }
    public int MaxQuota { get; set; }
    public bool IsActive { get; set; } = true;

    public Researcher? Researcher { get; set; }
}
