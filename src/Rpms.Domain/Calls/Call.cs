using Rpms.Domain.Enums;

namespace Rpms.Domain.Calls;

/// <summary>Research call (SRS 5.1 #01).</summary>
public class Call
{
    public int CallId { get; set; }
    public string Code { get; set; } = string.Empty;
    public string Title { get; set; } = string.Empty;
    public int FiscalYear { get; set; }
    public DateOnly OpenDate { get; set; }
    public DateOnly CloseDate { get; set; }
    public decimal MaxBudget { get; set; }
    public CallStatus Status { get; set; } = CallStatus.Draft;
    public DateTime CreatedAt { get; set; }

    public List<Criterion> Criteria { get; set; } = [];
    public List<CallCommittee> Committee { get; set; } = [];
}
