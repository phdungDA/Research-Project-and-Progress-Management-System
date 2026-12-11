using Rpms.Contracts.Proposals;
using Rpms.Wpf.Proposals;

namespace Rpms.Wpf.Decisions;

/// <summary>One budget line of the project a decision would create.</summary>
public sealed record PreviewLine(string Category, decimal Requested, decimal Planned);

/// <summary>
/// What the API will create from an approval (SRS 5.2, BR-03 (3)), shown before the decision is issued. WPF does not
/// reference Rpms.Domain, so this repeats ProjectPlan.ScaleBudget; the API's result is the one that is stored.
/// </summary>
public static class BudgetPreview
{
    private const decimal RoundingUnit = 1_000m;

    /// <summary>
    /// Each line = amount × approved / requested rounded down to 1,000 VND; the remainder goes to the largest line.
    /// </summary>
    public static IReadOnlyList<PreviewLine> Scale(IReadOnlyList<ProposalBudgetItemDto> items, decimal approvedBudget)
    {
        var requested = items.Sum(i => i.Amount);
        if (requested <= 0)
        {
            return [];
        }

        var lines = items
            .OrderByDescending(i => i.Amount)
            .ThenBy(i => BudgetRow.Categories.ToList().IndexOf(i.Category))
            .Select(i => new PreviewLine(
                i.Category, i.Amount, Math.Floor(i.Amount * approvedBudget / requested / RoundingUnit) * RoundingUnit))
            .ToList();

        lines[0] = lines[0] with { Planned = lines[0].Planned + approvedBudget - lines.Sum(l => l.Planned) };
        return lines;
    }

    /// <summary>end_date = start_date + duration_months months − 1 day.</summary>
    public static DateTime EndDate(DateTime startDate, int durationMonths) =>
        startDate.AddMonths(durationMonths).AddDays(-1);
}
