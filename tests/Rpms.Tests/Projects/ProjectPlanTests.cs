using Rpms.Domain.Enums;
using Rpms.Domain.Projects;
using Rpms.Domain.Reviews;

namespace Rpms.Tests.Projects;

public class ProjectPlanTests
{
    [Fact]
    public void Dates_follow_the_start_date_and_duration()
    {
        var start = new DateOnly(2026, 6, 1);
        var end = ProjectPlan.EndDate(start, 18);

        Assert.Equal(new DateOnly(2027, 11, 30), end); // TC-11
        Assert.Equal(new DateOnly(2026, 11, 30), ProjectPlan.MilestoneDueDate(start, 6, end));
        Assert.Equal(end, ProjectPlan.MilestoneDueDate(start, 24, end));
    }

    [Fact]
    public void Scaled_budget_rounds_down_and_gives_the_remainder_to_the_largest_line()
    {
        var lines = ProjectPlan.ScaleBudget(
            [(BudgetCategory.Equipment, 150_000_000m), (BudgetCategory.Personnel, 250_000_000m), (BudgetCategory.Publication, 50_000_000m)],
            420_000_000m); // TC-11

        var byCategory = lines.ToDictionary(l => l.Category, l => l.Amount);
        Assert.Equal(140_000_000m, byCategory[BudgetCategory.Equipment]);
        Assert.Equal(46_666_000m, byCategory[BudgetCategory.Publication]);
        Assert.Equal(233_334_000m, byCategory[BudgetCategory.Personnel]);
        Assert.Equal(420_000_000m, lines.Sum(l => l.Amount));
    }

    [Fact]
    public void Review_score_matches_the_SRS_example() =>
        Assert.Equal(76.50m, ReviewScoring.Total([(8m, 10m, 40m), (7m, 10m, 35m), (4m, 5m, 25m)]));
}
