using Rpms.Contracts.Budgets;

namespace Rpms.Application.Budgets;

public interface IBudgetService
{
    Task<ProjectBudgetResponse> GetAsync(int projectId, CancellationToken ct);

    Task<ProjectBudgetResponse> UpdateAsync(int projectId, UpdateBudgetsRequest request, CancellationToken ct);
}
