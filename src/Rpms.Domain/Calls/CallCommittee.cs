namespace Rpms.Domain.Calls;

/// <summary>Committee member responsible for a call (SRS 5.2 Call_Committee, BR-05).</summary>
public class CallCommittee
{
    public int CallId { get; set; }
    public int UserId { get; set; }

    public Call? Call { get; set; }
}
