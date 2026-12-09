using Rpms.Domain.Enums;
using Rpms.Domain.Projects;

namespace Rpms.Domain.Budgets;

/// <summary>Budget line of a project, one per category (SRS 5.1 #12).</summary>
public class Budget
{
    public int BudgetId { get; set; }
    public int ProjectId { get; set; }
    public BudgetCategory Category { get; set; }
    public decimal PlannedAmount { get; set; }

    public Project? Project { get; set; }
}
