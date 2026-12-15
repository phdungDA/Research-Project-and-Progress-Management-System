using Rpms.Domain.Enums;

namespace Rpms.Domain.Projects;

/// <summary>Dates and budget lines of a project created from an APPROVED decision (SRS 5.1 #09, 5.2).</summary>
public static class ProjectPlan
{
    private const decimal RoundingUnit = 1_000m;

    /// <summary>end_date = start_date + duration_months months − 1 day.</summary>
    public static DateOnly EndDate(DateOnly startDate, int durationMonths) =>
        startDate.AddMonths(durationMonths).AddDays(-1);

    /// <summary>start_date + target_month months − 1 day, never after the project end date.</summary>
    public static DateOnly MilestoneDueDate(DateOnly startDate, int targetMonth, DateOnly endDate)
    {
        var due = EndDate(startDate, targetMonth);
        return due > endDate ? endDate : due;
    }

    /// <summary>
    /// BR-03 (3): each line = amount × approved / requested rounded down to 1,000 VND; the remainder is added
    /// to the largest line, so the lines sum to <paramref name="approvedBudget"/> exactly.
    /// </summary>
    public static IReadOnlyList<(BudgetCategory Category, decimal Amount)> ScaleBudget(
        IReadOnlyCollection<(BudgetCategory Category, decimal Amount)> items,
        decimal approvedBudget)
    {
        var requested = items.Sum(i => i.Amount);
        var lines = items
            .OrderByDescending(i => i.Amount)
            .ThenBy(i => i.Category)
            .Select(i => (i.Category, Amount: Math.Floor(i.Amount * approvedBudget / requested / RoundingUnit) * RoundingUnit))
            .ToList();

        lines[0] = (lines[0].Category, lines[0].Amount + approvedBudget - lines.Sum(l => l.Amount));
        return lines;
    }
}
